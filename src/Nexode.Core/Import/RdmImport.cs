using System.Globalization;
using System.Xml.Linq;
using Nexode.Core.Model;
using Nexode.Core.Theming;

namespace Nexode.Core.Import;

/// <summary>Devolutions Remote Desktop Manager export (.rdm XML).</summary>
public static partial class ForeignImporters
{
    /// <summary>
    /// Reads an RDM export: folders from the group paths, RDP, SSH, Telnet, VNC, FTP/SFTP/SCP, web and PowerShell entries,
    /// user names, descriptions and folder colors. RDM encrypts stored passwords with its own key, so they are counted, not read.
    /// </summary>
    public static ForeignImport ReadRdm(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root;
        if (root is null || root.Name.LocalName != "RDMExport" && root.Element("Connections") is null && root.Name.LocalName != "ArrayOfConnection")
            throw new InvalidDataException("Not a Remote Desktop Manager export.");

        var result = new ForeignImport { Format = ForeignFormat.Rdm, SourceName = "Remote Desktop Manager" };
        var connections = (root.Element("Connections") ?? root).Elements("Connection").ToList();
        var folders = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        // Group entries first so their names, colors and descriptions win over implicit folders.
        var groups = connections.Where(c => RdmVal(c, "ConnectionType") == "Group")
            .OrderBy(c => (RdmVal(c, "Group") ?? "").Count(ch => ch == '\\')).ToList();

        Guid? Folder(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim('\\');
            if (folders.TryGetValue(path, out var known)) return known.Id;
            var cut = path.LastIndexOf('\\');
            var parent = cut < 0 ? null : Folder(path[..cut]);
            var e = result.Add(EntryKind.Folder, cut < 0 ? path : path[(cut + 1)..], parent, "folder:" + path.ToLowerInvariant());
            folders[path] = e;
            return e.Id;
        }

        foreach (var g in groups)
        {
            var path = (RdmVal(g, "Group") ?? RdmVal(g, "Name") ?? "").Trim('\\');
            if (path.Length == 0) continue;
            var id = Folder(path);
            var folder = result.Entries.First(e => e.Id == id);
            if (RdmVal(g, "Name") is { Length: > 0 } name) folder.Name = name.Trim();
            folder.Description = RdmVal(g, "Description");
            if (RdmColor(g) is { } color) folder.ColorHue = color;
            RdmCommon(g, folder);
        }

        foreach (var c in connections)
        {
            var type = RdmVal(c, "ConnectionType") ?? "";
            if (type == "Group") continue;
            var kind = RdmKind(type, c);
            if (kind is null)
            {
                result.Warnings.Add($"Skipped ({type}): {RdmVal(c, "Name")}");
                continue;
            }

            var parent = Folder(RdmVal(c, "Group"));
            var key = RdmVal(c, "ID") is { Length: > 0 } rid ? "id:" + rid.ToLowerInvariant() : "path:" + RdmVal(c, "Group") + "/" + RdmVal(c, "Name");
            var e = result.Add(kind.Value, RdmVal(c, "Name") ?? "", parent, key);
            e.Description = RdmVal(c, "Description");
            if (RdmColor(c) is { } color) e.ColorHue = color;
            RdmAddress(c, e);
            RdmCommon(c, e);
            if (c.Descendants().Any(x => x.Name.LocalName is "Password" or "SafePassword" or "EncryptedPassword" && x.Value.Length > 0)) result.UndecryptedSecrets++;
        }

        return result;
    }

    private static EntryKind? RdmKind(string type, XElement c) => type switch
    {
        "RDPConfigured" or "RDPFilename" or "RDP" => EntryKind.Rdp,
        "SSHShell" or "Putty" => RdmVal(c, "Terminal", "Protocol") is "Telnet" ? EntryKind.Telnet : EntryKind.Ssh,
        "Telnet" => EntryKind.Telnet,
        "VNC" or "TightVNC" or "UltraVNC" or "RealVNC" or "AppleRemoteDesktop" => EntryKind.Vnc,
        "WebBrowser" or "Website" => EntryKind.Web,
        "FTP" or "FTPNative" or "FileZilla" => EntryKind.Ftp,
        "SFTP" or "WinSCP" => EntryKind.Sftp,
        "SCP" => EntryKind.Scp,
        "PowerShell" or "PowerShellRemoteConsole" => EntryKind.PowerShell,
        "Credential" => EntryKind.Credential,
        "DataEntry" or "Document" => EntryKind.Note,
        _ => null
    };

    private static void RdmAddress(XElement c, Entry e)
    {
        if (e.Kind == EntryKind.Web)
        {
            e.Url = RdmVal(c, "WebBrowserUrl") ?? RdmVal(c, "Url");
            if (RdmVal(c, "OpenEmbedded") is "false" or "False") e.SetSetting(SettingKeys.WebExternal, "1");
            return;
        }

        var host = RdmVal(c, "Terminal", "Host") ?? RdmVal(c, "VNC", "Host") ?? RdmVal(c, "FTP", "Host") ?? RdmVal(c, "Url") ?? RdmVal(c, "Host");
        if (string.IsNullOrWhiteSpace(host)) return;
        host = host.Trim();
        var port = RdmInt(RdmVal(c, "Terminal", "HostPort") ?? RdmVal(c, "RDP", "Port") ?? RdmVal(c, "VNC", "Port") ?? RdmVal(c, "Port"));
        // "host:3390" (not IPv6)
        var colon = host.LastIndexOf(':');
        if (colon > 0 && host.IndexOf(':') == colon && RdmInt(host[(colon + 1)..]) is { } p)
        {
            port ??= p;
            host = host[..colon];
        }

        e.Host = host;
        if (port is { } pp && pp != EntryKinds.DefaultPort(e.Kind)) e.Port = pp;
        if (e.Kind == EntryKind.Rdp && RdmVal(c, "RDP", "AdminMode") is "true" or "True") e.SetSetting(SettingKeys.RdpAdmin, "1");
    }

    private static void RdmCommon(XElement c, Entry e)
    {
        var user = RdmVal(c, "UserName") ?? RdmVal(c, "Terminal", "Username") ?? RdmVal(c, "RDP", "UserName") ?? RdmVal(c, "VNC", "Username") ?? RdmVal(c, "Credentials", "UserName");
        if (string.IsNullOrWhiteSpace(user)) return;
        var domain = RdmVal(c, "Domain") ?? RdmVal(c, "RDP", "Domain") ?? RdmVal(c, "Credentials", "Domain");
        var slash = user.IndexOf('\\');
        if (slash > 0 && domain is null)
        {
            domain = user[..slash];
            user = user[(slash + 1)..];
        }

        e.CredentialMode = CredentialMode.Own;
        e.Username = user.Trim();
        e.Domain = string.IsNullOrWhiteSpace(domain) ? null : domain.Trim();
    }

    private static double? RdmColor(XElement c)
    {
        var hex = RdmVal(c, "ForeColor") ?? RdmVal(c, "Color") ?? RdmVal(c, "BackColor");
        return hex is not null && Rgb.TryParse(hex, out var rgb) ? FolderColors.Fixed(rgb) : null;
    }

    private static string? RdmVal(XElement c, params string[] path)
    {
        XElement? node = c;
        foreach (var p in path) node = node?.Element(p);
        return node is null || string.IsNullOrWhiteSpace(node.Value) ? null : node.Value;
    }

    private static int? RdmInt(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v is > 0 and < 65536 ? v : null;
}
