using Nexode.Core.Import;
using Nexode.Core.Model;
using Nexode.Core.Security;
using Nexode.Core.Theming;
using Nexode.Core.Updates;
using Xunit;

namespace Nexode.Core.Tests;

/// <summary>v0.0.9: Remote Desktop Manager export, list formats, password generator, fixed colors.</summary>
public class Import3Tests
{
    // Shape of a real RDM 2025.3 export, anonymized (reserved example names only).
    private const string Rdm = """
        <?xml version="1.0" encoding="utf-8"?>
        <RDMExport>
          <Connections>
            <Connection>
              <WebBrowserUrl>https://admin.example.com/home</WebBrowserUrl>
              <ConnectionSubType>Default</ConnectionSubType>
              <ConnectionType>WebBrowser</ConnectionType>
              <Group>Contoso\Web panels\Cloud</Group>
              <ID>2c028a90-cf3f-46b8-a068-a828b1963d63</ID>
              <Name>Admin portal</Name>
              <OpenEmbedded>true</OpenEmbedded>
            </Connection>
            <Connection>
              <ColorMode>Inherited</ColorMode>
              <ConnectionType>Group</ConnectionType>
              <ForeColor>#FFC0FF</ForeColor>
              <Group>Contoso\App servers</Group>
              <ID>4b18f56a-847b-491d-9497-fb53690d1963</ID>
              <Name>App servers</Name>
              <Description>Application hosts</Description>
            </Connection>
            <Connection>
              <ConnectionType>SSHShell</ConnectionType>
              <Group>Contoso\App servers</Group>
              <ID>5d822ccf-7139-4913-9cea-02e25d36bf44</ID>
              <Name>Wiki (srv-wiki)</Name>
              <Terminal>
                <Host>srv-wiki.example.com</Host>
                <HostPort>2222</HostPort>
                <Username>admin</Username>
              </Terminal>
            </Connection>
            <Connection>
              <Url>srv-print01:3390</Url>
              <ConnectionType>RDPConfigured</ConnectionType>
              <Description>Print server
        Owner: IT</Description>
              <Group>Contoso\Print servers</Group>
              <ID>a1598cbe-760d-44d3-8a5a-9a0cf972a885</ID>
              <Name>srv-print01</Name>
              <UserName>EXAMPLE\svc-print</UserName>
              <Password>encrypted-by-rdm</Password>
            </Connection>
            <Connection>
              <ConnectionType>Sharepoint</ConnectionType>
              <Group>Contoso</Group>
              <ID>f1598cbe-760d-44d3-8a5a-9a0cf972a885</ID>
              <Name>Unsupported</Name>
            </Connection>
          </Connections>
          <DatabaseID>00000000-0000-0000-0000-000000000000</DatabaseID>
          <Version>2</Version>
        </RDMExport>
        """;

    [Fact]
    public void ReadsRemoteDesktopManagerExport()
    {
        var r = ForeignImporters.ReadRdm(Rdm);
        var folders = r.Entries.Where(e => e.Kind == EntryKind.Folder).ToList();
        Assert.Equal(["Contoso", "App servers", "Web panels", "Cloud", "Print servers"], folders.Select(f => f.Name).ToList());
        var app = folders.Single(f => f.Name == "App servers");
        Assert.Equal("Application hosts", app.Description);
        Assert.True(FolderColors.IsFixed(app.ColorHue!.Value));
        Assert.Equal("#FFC0FF", FolderColors.FixedRgb(app.ColorHue.Value).ToHex());

        var web = r.Entries.Single(e => e.Kind == EntryKind.Web);
        Assert.Equal("https://admin.example.com/home", web.Url);
        Assert.Equal(folders.Single(f => f.Name == "Cloud").Id, web.ParentId);

        var ssh = r.Entries.Single(e => e.Kind == EntryKind.Ssh);
        Assert.Equal(("srv-wiki.example.com", 2222, "admin"), (ssh.Host, ssh.Port, ssh.Username));
        Assert.Equal(app.Id, ssh.ParentId);

        var rdp = r.Entries.Single(e => e.Kind == EntryKind.Rdp);
        Assert.Equal(("srv-print01", 3390, "svc-print", "EXAMPLE"), (rdp.Host, rdp.Port, rdp.Username, rdp.Domain));
        Assert.Contains("Owner: IT", rdp.Description);
        Assert.Equal(1, r.UndecryptedSecrets);
        Assert.Single(r.Warnings);

        // Same file again: same ids (the import preview shows "identical" instead of duplicates).
        Assert.Equal(r.Entries.Select(e => e.Id), ForeignImporters.ReadRdm(Rdm).Entries.Select(e => e.Id));
    }

    [Fact]
    public void DetectsRdmByExtensionAndContent()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var a = Path.Combine(dir.FullName, "export.rdm");
            var b = Path.Combine(dir.FullName, "export.xml");
            File.WriteAllText(a, Rdm);
            File.WriteAllText(b, Rdm);
            Assert.Equal(ForeignFormat.Rdm, ForeignImporters.Detect(a));
            Assert.Equal(ForeignFormat.Rdm, ForeignImporters.Detect(b));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void ReadsCsvWithLooseColumnNames()
    {
        var csv = "﻿Name;Type;Group;Hostname;Port;User;Password;Tags\r\n" +
                  "Web 1;SSH;Customers/A;web1.example.com;22;deploy;s3cret;linux, web\r\n" +
                  "\"Portal; main\";Website;Customers/A;;;;;\r\n" +
                  "Db;rdp;Customers/B;db.example.com;3390;EXAMPLE\\sa;;\r\n";
        var r = ListImport.FromRows(ListImport.ParseCsv(csv), "list.csv");
        Assert.Equal(3, r.Entries.Count(e => e.Kind != EntryKind.Folder));
        var ssh = r.Entries.Single(e => e.Kind == EntryKind.Ssh);
        Assert.Equal(("web1.example.com", (int?)null, "deploy"), (ssh.Host, ssh.Port, ssh.Username));
        Assert.Equal(["linux", "web"], ssh.Tags);
        Assert.Equal("s3cret", r.Secrets.Single(s => s.EntryId == ssh.Id).Value);
        Assert.Equal("Portal; main", r.Entries.Single(e => e.Kind == EntryKind.Web).Name);
        var rdp = r.Entries.Single(e => e.Kind == EntryKind.Rdp);
        Assert.Equal(("EXAMPLE", "sa", 3390), (rdp.Domain, rdp.Username, rdp.Port));
        Assert.Equal(3, r.Entries.Count(e => e.Kind == EntryKind.Folder)); // Customers, A, B
    }

    [Fact]
    public void ListExportRoundTripsInEveryFormat()
    {
        var folder = new Entry { Kind = EntryKind.Folder, Name = "Lab" };
        var rdp = new Entry { Kind = EntryKind.Rdp, Name = "dc01", Host = "dc01.example.com", Port = 3390, Username = "admin", ParentId = folder.Id, Tags = ["ad"] };
        var web = new Entry { Kind = EntryKind.Web, Name = "Wiki <main>", Url = "https://wiki.example.com", ParentId = folder.Id };
        var tree = new Nexode.Core.Tree.EntryTree([folder, rdp, web]);
        var rows = ListExport.Rows(tree, [rdp, web], _ => null);

        foreach (var format in new[] { ListFormat.Csv, ListFormat.Json, ListFormat.Xml, ListFormat.Xlsx })
        {
            var dir = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(dir.FullName, "list." + format.ToString().ToLowerInvariant());
                File.WriteAllBytes(path, ListExport.Write(format, rows, "Test"));
                Assert.True(ListImport.Detect(path), format.ToString());
                var r = ListImport.Read(path);
                var back = r.Entries.Single(e => e.Kind == EntryKind.Rdp);
                Assert.Equal(("dc01.example.com", 3390, "admin"), (back.Host, back.Port, back.Username));
                Assert.Equal("Lab", r.Entries.Single(e => e.Id == back.ParentId).Name);
                Assert.Equal("Wiki <main>", r.Entries.Single(e => e.Kind == EntryKind.Web).Name);
            }
            finally
            {
                dir.Delete(true);
            }
        }

        var html = System.Text.Encoding.UTF8.GetString(ListExport.Write(ListFormat.Html, rows, "Test"));
        Assert.Contains("Wiki &lt;main&gt;", html);
        Assert.DoesNotContain("password", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PasswordGeneratorHonorsOptions()
    {
        var o = new PasswordOptions { Length = 32, Symbols = false };
        for (var i = 0; i < 50; i++)
        {
            var pw = PasswordGenerator.Generate(o);
            Assert.Equal(32, pw.Length);
            Assert.True(pw.All(char.IsLetterOrDigit));
            Assert.Contains(pw, char.IsUpper);
            Assert.Contains(pw, char.IsLower);
            Assert.Contains(pw, char.IsDigit);
            Assert.DoesNotContain(pw, c => "0Oo1lI".Contains(c));
        }

        Assert.Equal(5, PasswordGenerator.Generate(new PasswordOptions { Passphrase = true, Length = 5, Digits = false, Symbols = true }).Split('-').Length);
        Assert.True(PasswordGenerator.Entropy(new PasswordOptions()) > 100);
    }

    [Fact]
    public void FixedColorsKeepTheirValue()
    {
        var v = FolderColors.Fixed("#E5243B");
        Assert.True(FolderColors.IsFixed(v));
        Assert.Equal("#E5243B", FolderColors.ToRgb(v, dark: true).ToHex());
        Assert.Equal("#E5243B", FolderColors.ToRgb(v, dark: false).ToHex());
        Assert.False(FolderColors.IsFixed(359.9));
        Assert.True(FolderColors.Distance(v, FolderColors.HueOf(v)) < 0.01);
    }

    [Fact]
    public void ReleaseTagsWithoutPrefix()
    {
        Assert.True(ReleaseInfo.IsNewer("0.0.9", "0.0.8"));
        Assert.True(ReleaseInfo.IsNewer("0.0.10", "0.0.9"));
        Assert.False(ReleaseInfo.IsNewer("0.0.8", "v0.0.8"));
    }
}
