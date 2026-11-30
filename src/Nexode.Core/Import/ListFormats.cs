using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Nexode.Core.Model;
using Nexode.Core.Theming;
using Nexode.Core.Tree;

namespace Nexode.Core.Import;

public enum ListFormat
{
    Csv,
    Json,
    Xml,
    Xlsx,
    Html
}

/// <summary>
/// Flat connection lists (one row per entry, folders as a path column) in CSV/TSV, JSON, XML and XLSX.
/// Column names are matched loosely ("Host", "Hostname", "Computer", ...), so lists from spreadsheets and other tools work.
/// </summary>
public static class ListImport
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = "name", ["title"] = "name", ["entry"] = "name", ["displayname"] = "name", ["connectionname"] = "name",
        ["type"] = "type", ["kind"] = "type", ["connectiontype"] = "type", ["protocol"] = "type",
        ["folder"] = "folder", ["group"] = "folder", ["path"] = "folder", ["parent"] = "folder", ["groupname"] = "folder",
        ["host"] = "host", ["hostname"] = "host", ["computer"] = "host", ["computername"] = "host", ["server"] = "host", ["address"] = "host", ["ip"] = "host", ["ipaddress"] = "host",
        ["port"] = "port",
        ["url"] = "url", ["weburl"] = "url", ["webbrowserurl"] = "url", ["website"] = "url",
        ["username"] = "user", ["user"] = "user", ["login"] = "user", ["account"] = "user",
        ["domain"] = "domain",
        ["password"] = "password", ["pass"] = "password", ["pwd"] = "password",
        ["description"] = "description", ["comment"] = "description", ["comments"] = "description",
        ["notes"] = "notes",
        ["tags"] = "tags", ["keywords"] = "tags",
        ["color"] = "color", ["colour"] = "color",
        ["environment"] = "environment", ["env"] = "environment",
        ["id"] = "id"
    };

    /// <summary>Columns written on export, in order.</summary>
    public static readonly string[] Columns = ["Name", "Type", "Folder", "Host", "Port", "Url", "Username", "Domain", "Environment", "Tags", "Color", "Description"];

    public static ListFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" or ".tsv" or ".txt" => ListFormat.Csv,
        ".json" => ListFormat.Json,
        ".xml" => ListFormat.Xml,
        ".xlsx" => ListFormat.Xlsx,
        ".html" or ".htm" => ListFormat.Html,
        _ => null
    };

    /// <summary>True when the file holds a list with at least a name or host column.</summary>
    public static bool Detect(string path)
    {
        try
        {
            var rows = ReadRows(path);
            return rows.Count > 0 && rows[0].Keys.Any(k => Key(k) is "name" or "host" or "url");
        }
        catch (Exception ex) when (ex is IOException or JsonException or System.Xml.XmlException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static ForeignImport Read(string path) => FromRows(ReadRows(path), Path.GetFileName(path));

    public static List<Dictionary<string, string>> ReadRows(string path) => FormatOf(path) switch
    {
        ListFormat.Csv => ParseCsv(File.ReadAllText(path)),
        ListFormat.Json => ParseJson(File.ReadAllText(path)),
        ListFormat.Xml => ParseXml(File.ReadAllText(path)),
        ListFormat.Xlsx => ParseXlsx(File.ReadAllBytes(path)),
        _ => throw new InvalidDataException("Unsupported list format.")
    };

    private static string? Key(string column)
    {
        var k = new string(column.Where(char.IsLetterOrDigit).ToArray());
        return Aliases.TryGetValue(k, out var v) ? v : null;
    }

    public static ForeignImport FromRows(IReadOnlyList<Dictionary<string, string>> rows, string sourceName)
    {
        var result = new ForeignImport { Format = ForeignFormat.List, SourceName = sourceName };
        var folders = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        Guid? Folder(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return null;
            Guid? parent = null;
            for (var i = 0; i < parts.Length; i++)
            {
                var key = string.Join('/', parts.Take(i + 1));
                if (!folders.TryGetValue(key, out var f))
                {
                    f = result.Add(EntryKind.Folder, parts[i], parent, "folder:" + key.ToLowerInvariant());
                    folders[key] = f;
                }

                parent = f.Id;
            }

            return parent;
        }

        var line = 1;
        foreach (var raw in rows)
        {
            line++;
            var row = new Dictionary<string, string>();
            foreach (var (k, v) in raw)
            {
                if (Key(k) is { } key && !string.IsNullOrWhiteSpace(v)) row.TryAdd(key, v.Trim());
            }

            string? Get(string k) => row.TryGetValue(k, out var v) ? v : null;
            var host = Get("host");
            var url = Get("url");
            var name = Get("name") ?? host ?? url;
            if (name is null) continue;

            var kind = ParseKind(Get("type"), host, url);
            if (kind is null)
            {
                result.Warnings.Add($"Row {line}: unknown type \"{Get("type")}\"");
                continue;
            }

            if (kind == EntryKind.Folder)
            {
                var path = string.IsNullOrEmpty(Get("folder")) ? name : Get("folder") + "/" + name;
                var id = Folder(path)!.Value;
                var f = result.Entries.First(e => e.Id == id);
                Details(f, Get);
                continue;
            }

            var parent = Folder(Get("folder"));
            var stable = Get("id") is { } rid ? "id:" + rid.ToLowerInvariant() : $"{Get("folder")}/{name}/{host ?? url}".ToLowerInvariant();
            var e = result.Add(kind.Value, name, parent, stable);
            if (EntryKinds.HasUrl(kind.Value)) e.Url = url ?? (host is null ? null : "https://" + host);
            else if (host is not null) e.Host = host;
            if (int.TryParse(Get("port"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port is > 0 and < 65536 && port != EntryKinds.DefaultPort(kind.Value))
                e.Port = port;
            if (Get("user") is { } user)
            {
                e.CredentialMode = CredentialMode.Own;
                var slash = user.IndexOf('\\');
                if (slash > 0 && Get("domain") is null)
                {
                    e.Domain = user[..slash];
                    user = user[(slash + 1)..];
                }

                e.Username = user;
            }

            if (Get("domain") is { } domain) e.Domain = domain;
            result.Secret(e, Get("password"));
            Details(e, Get);
        }

        return result;
    }

    private static void Details(Entry e, Func<string, string?> get)
    {
        if (get("description") is { } d) e.Description = d;
        if (get("notes") is { } n) e.Notes = n;
        if (get("tags") is { } t) e.Tags = t.Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        if (get("color") is { } c && Rgb.TryParse(c, out var rgb)) e.ColorHue = FolderColors.Fixed(rgb);
        if (get("environment") is { } env) e.EnvironmentId = env.ToLowerInvariant() switch
        {
            "production" or "prod" => "production",
            "staging" => "staging",
            "test" => "test",
            "development" or "dev" => "development",
            _ => e.EnvironmentId
        };
    }

    public static EntryKind? ParseKind(string? type, string? host, string? url)
    {
        if (string.IsNullOrWhiteSpace(type)) return url is not null && host is null ? EntryKind.Web : host is not null ? EntryKind.Rdp : null;
        var t = new string(type.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return t switch
        {
            "folder" or "group" or "directory" => EntryKind.Folder,
            "rdp" or "rdpconfigured" or "remotedesktop" or "mstsc" => EntryKind.Rdp,
            "ssh" or "sshshell" or "putty" or "ssh2" => EntryKind.Ssh,
            "sftp" => EntryKind.Sftp,
            "ftp" or "ftps" or "ftpes" => EntryKind.Ftp,
            "scp" => EntryKind.Scp,
            "webdav" or "dav" or "davs" => EntryKind.WebDav,
            "s3" => EntryKind.S3,
            "vnc" => EntryKind.Vnc,
            "telnet" => EntryKind.Telnet,
            "serial" or "com" => EntryKind.Serial,
            "web" or "website" or "webbrowser" or "http" or "https" or "url" => EntryKind.Web,
            "powershell" or "winrm" or "ps" => EntryKind.PowerShell,
            "command" or "cmd" or "application" => EntryKind.Command,
            "database" or "db" or "sql" or "sqlite" => EntryKind.Database,
            "credential" or "credentials" => EntryKind.Credential,
            "note" or "notes" => EntryKind.Note,
            "host" or "computer" => EntryKind.Host,
            _ => Enum.TryParse<EntryKind>(type, true, out var k) ? k : null
        };
    }

    // ------------------------------------------------------------------ readers

    public static List<Dictionary<string, string>> ParseCsv(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var firstLine = text.Split('\n', 2)[0];
        var delimiter = new[] { ';', ',', '\t' }.OrderByDescending(d => firstLine.Count(c => c == d)).First();
        var records = new List<List<string>>();
        var field = new StringBuilder();
        var record = new List<string>();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"' && field.Length == 0) quoted = true;
            else if (c == delimiter)
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                record.Add(field.ToString());
                field.Clear();
                if (record.Any(f => f.Length > 0)) records.Add(record);
                record = [];
            }
            else field.Append(c);
        }

        record.Add(field.ToString());
        if (record.Any(f => f.Length > 0)) records.Add(record);
        return ToRows(records);
    }

    private static List<Dictionary<string, string>> ToRows(List<List<string>> records)
    {
        var rows = new List<Dictionary<string, string>>();
        if (records.Count == 0) return rows;
        var header = records[0];
        foreach (var r in records.Skip(1))
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Count && i < r.Count; i++)
            {
                if (header[i].Length > 0) row.TryAdd(header[i].Trim(), r[i]);
            }

            rows.Add(row);
        }

        return rows;
    }

    public static List<Dictionary<string, string>> ParseJson(string text)
    {
        var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var array = node as JsonArray ?? (node as JsonObject)?.Select(p => p.Value).OfType<JsonArray>().FirstOrDefault()
            ?? throw new InvalidDataException("No list found.");
        var rows = new List<Dictionary<string, string>>();
        foreach (var item in array.OfType<JsonObject>())
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in item)
            {
                if (v is JsonValue val) row[k] = val.ToString();
                else if (v is JsonArray arr) row[k] = string.Join(", ", arr.Select(a => a?.ToString()));
            }

            rows.Add(row);
        }

        return rows;
    }

    public static List<Dictionary<string, string>> ParseXml(string text)
    {
        var root = XDocument.Parse(text).Root ?? throw new InvalidDataException("Empty XML.");
        // The record list is the element with the most children of the same name.
        var list = root.DescendantsAndSelf().Where(e => e.HasElements)
            .OrderByDescending(e => e.Elements().GroupBy(c => c.Name).Max(g => g.Count())).First();
        var rows = new List<Dictionary<string, string>>();
        foreach (var rec in list.Elements())
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in rec.Attributes()) row[a.Name.LocalName] = a.Value;
            foreach (var f in rec.Elements().Where(f => !f.HasElements)) row[f.Name.LocalName] = f.Value;
            rows.Add(row);
        }

        return rows;
    }

    public static List<Dictionary<string, string>> ParseXlsx(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var shared = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is { } ss)
        {
            using var s = ss.Open();
            shared.AddRange(XDocument.Load(s).Root!.Elements(ns + "si").Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value))));
        }

        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml") ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal))
            ?? throw new InvalidDataException("No worksheet.");
        XDocument doc;
        using (var s = sheet.Open()) doc = XDocument.Load(s);
        var records = new List<List<string>>();
        foreach (var row in doc.Descendants(ns + "row"))
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(ns + "c"))
            {
                var col = ColumnIndex((string?)c.Attribute("r") ?? "");
                while (col >= 0 && cells.Count < col) cells.Add("");
                var type = (string?)c.Attribute("t");
                var v = c.Element(ns + "v")?.Value ?? "";
                var text = type switch
                {
                    "s" when int.TryParse(v, out var i) && i < shared.Count => shared[i],
                    "inlineStr" => string.Concat(c.Descendants(ns + "t").Select(t => t.Value)),
                    "b" => v == "1" ? "true" : "false",
                    _ => v
                };
                cells.Add(text);
            }

            if (cells.Any(x => x.Length > 0)) records.Add(cells);
        }

        return ToRows(records);
    }

    private static int ColumnIndex(string reference)
    {
        var n = 0;
        foreach (var ch in reference.TakeWhile(char.IsLetter)) n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        return n - 1;
    }
}

/// <summary>Writes a flat connection list. Passwords are never part of a list export (use a protected .nexode export for that).</summary>
public static class ListExport
{
    public static List<string[]> Rows(EntryTree tree, IEnumerable<Entry> entries, Func<string?, string?> environmentName)
    {
        var rows = new List<string[]>();
        foreach (var e in entries)
        {
            var folder = string.Join("/", tree.Ancestors(e).Reverse().Select(a => a.Name));
            rows.Add(
            [
                e.Name, e.Kind.ToString(), folder, e.Host ?? "", e.Port?.ToString(CultureInfo.InvariantCulture) ?? "", e.Url ?? "", e.Username ?? "", e.Domain ?? "",
                environmentName(e.EnvironmentId) ?? "", string.Join(", ", e.Tags), e.ColorHue is { } h ? FolderColors.ToRgb(h, true).ToHex() : "", e.Description ?? ""
            ]);
        }

        return rows;
    }

    public static byte[] Write(ListFormat format, IReadOnlyList<string[]> rows, string title) => format switch
    {
        ListFormat.Csv => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Csv(rows))).ToArray(),
        ListFormat.Json => Encoding.UTF8.GetBytes(new JsonArray(rows.Select(r => (JsonNode)new JsonObject(ListImport.Columns.Zip(r)
            .Select(p => KeyValuePair.Create(p.First, (JsonNode?)JsonValue.Create(p.Second))))).ToArray()).ToJsonString(new JsonSerializerOptions { WriteIndented = true })),
        ListFormat.Xml => Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + new XElement("Connections",
            rows.Select(r => new XElement("Connection", ListImport.Columns.Zip(r).Where(p => p.Second.Length > 0).Select(p => new XElement(p.First, p.Second)))))),
        ListFormat.Xlsx => Xlsx(rows),
        ListFormat.Html => Encoding.UTF8.GetBytes(Html(rows, title)),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static string Csv(IReadOnlyList<string[]> rows)
    {
        static string Q(string s) => s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var sb = new StringBuilder();
        sb.Append(string.Join(';', ListImport.Columns)).Append("\r\n");
        foreach (var r in rows) sb.Append(string.Join(';', r.Select(Q))).Append("\r\n");
        return sb.ToString();
    }

    public static string Html(IReadOnlyList<string[]> rows, string title)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("<!doctype html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append("</title>\n<style>")
            .Append("body{font-family:Segoe UI,system-ui,sans-serif;margin:24px;color:#1c1a27}h1{font-size:20px}")
            .Append("table{border-collapse:collapse;width:100%;font-size:13px}th,td{text-align:left;padding:6px 10px;border-bottom:1px solid #ddd}")
            .Append("th{background:#f2f1f7}tr:nth-child(even) td{background:#fafafa}@media print{body{margin:0}}</style></head><body>\n")
            .Append("<h1>").Append(E(title)).Append("</h1>\n<p>").Append(rows.Count.ToString(CultureInfo.InvariantCulture)).Append(" entries · ")
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append("</p>\n<table><thead><tr>");
        foreach (var c in ListImport.Columns) sb.Append("<th>").Append(E(c)).Append("</th>");
        sb.Append("</tr></thead><tbody>\n");
        foreach (var r in rows)
        {
            sb.Append("<tr>");
            foreach (var v in r) sb.Append("<td>").Append(E(v)).Append("</td>");
            sb.Append("</tr>\n");
        }

        sb.Append("</tbody></table></body></html>\n");
        return sb.ToString();
    }

    /// <summary>Minimal single-sheet workbook with inline strings (opens in Excel and LibreOffice).</summary>
    public static byte[] Xlsx(IReadOnlyList<string[]> rows)
    {
        static string Col(int i)
        {
            var s = "";
            for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s;
            return s;
        }

        static string X(string s) => System.Security.SecurityElement.Escape(new string(s.Where(c => c >= 0x20 || c is '\t' or '\n' or '\r').ToArray()));

        var sheet = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        var all = new List<string[]> { ListImport.Columns };
        all.AddRange(rows);
        for (var r = 0; r < all.Count; r++)
        {
            sheet.Append("<row r=\"").Append(r + 1).Append("\">");
            for (var c = 0; c < all[r].Length; c++)
            {
                if (all[r][c].Length == 0) continue;
                sheet.Append("<c r=\"").Append(Col(c)).Append(r + 1).Append("\" t=\"inlineStr\"").Append(r == 0 ? " s=\"1\"" : "").Append("><is><t xml:space=\"preserve\">")
                    .Append(X(all[r][c])).Append("</t></is></c>");
            }

            sheet.Append("</row>");
        }

        sheet.Append("</sheetData></worksheet>");

        var files = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>",
            ["_rels/.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Connections\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>",
            ["xl/styles.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
                "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>" +
                "<cellXfs count=\"2\"><xf fontId=\"0\"/><xf fontId=\"1\" applyFont=\"1\"/></cellXfs></styleSheet>",
            ["xl/worksheets/sheet1.xml"] = sheet.ToString()
        };

        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(content);
            }
        }

        return ms.ToArray();
    }
}
