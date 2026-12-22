using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Core.Services;

namespace WinStickies.Core.Tests;

public sealed class ContextMatcherTests
{
    [Fact]
    public void MatchesByPriority_UrlBeatsDomainAndApp()
    {
        var matcher = new ContextMatcher();

        var appNote = new StickyNote { Id = "n-app", Title = "Chrome general" };
        appNote.ContextLinks.Add(new NoteContextLink
        {
            NoteId = appNote.Id,
            LinkType = ContextLinkType.App,
            MatchValue = "chrome.exe",
            DisplayLabel = "Chrome"
        });

        var domainNote = new StickyNote { Id = "n-domain", Title = "GitHub notes" };
        domainNote.ContextLinks.Add(new NoteContextLink
        {
            NoteId = domainNote.Id,
            LinkType = ContextLinkType.Domain,
            MatchValue = "github.com",
            DisplayLabel = "github.com"
        });

        var urlNote = new StickyNote { Id = "n-url", Title = "PR checklist" };
        urlNote.ContextLinks.Add(new NoteContextLink
        {
            NoteId = urlNote.Id,
            LinkType = ContextLinkType.Url,
            MatchValue = "https://github.com/org/repo/pull/42",
            DisplayLabel = "PR #42"
        });

        var context = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            WindowTitle: "PR #42 - Google Chrome",
            Url: "https://github.com/org/repo/pull/42",
            Domain: "github.com",
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([appNote, domainNote, urlNote], context);

        Assert.Equal(3, matches.Count);
        Assert.Equal("n-url", matches[0].Note.Id);
        Assert.Equal("n-domain", matches[1].Note.Id);
        Assert.Equal("n-app", matches[2].Note.Id);
    }

    [Fact]
    public void Repository_PersistsNoteAndContextLinks()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "WinStickies_Tests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var db = new DatabaseInitializer(tempDir);
            db.Initialize();
            var repo = new NoteRepository(db);

            var note = new StickyNote
            {
                Title = "Arquitectura",
                ContentMarkdown = "# Hola\n- [ ] Probar snapping",
                ColorTheme = "blue",
                IsCollapsed = true,
                ExpandedHeight = 360
            };
            repo.Upsert(note);
            repo.AddContextLink(new NoteContextLink
            {
                NoteId = note.Id,
                LinkType = ContextLinkType.App,
                MatchValue = "Code.exe",
                DisplayLabel = "VS Code"
            });

            var loaded = repo.GetById(note.Id);
            Assert.NotNull(loaded);
            Assert.Equal("Arquitectura", loaded.Title);
            Assert.True(loaded.IsCollapsed);
            Assert.Equal(360, loaded.ExpandedHeight);
            Assert.Single(loaded.ContextLinks);
            Assert.Equal("Code.exe", loaded.ContextLinks[0].MatchValue);
        }
        finally
        {
            DatabaseInitializer.ClearAllPools();
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void MarkdownPreviewHelper_StripsSyntaxAndSkipsDuplicateTitle()
    {
        var md = """
            # Lista de compra

            - [ ] **Leche** y pan
            - Visitar [GitHub](https://github.com)
            ![foto](https://attachments.local/a.png)
            """;

        var preview = MarkdownPreviewHelper.ExtractPreview(md, title: "Lista de compra");

        Assert.DoesNotContain("Lista de compra", preview);
        Assert.DoesNotContain("**", preview);
        Assert.Contains("Leche y pan", preview);
        Assert.Contains("Visitar GitHub", preview);
        Assert.Contains("[Imagen]", preview);
    }

    [Theory]
    [InlineData("https://github.com/org/repo", "github.com")]
    [InlineData("http://docs.microsoft.com/en-us/dotnet", "docs.microsoft.com")]
    [InlineData("github.com/org/repo/pull/42", "github.com")]
    [InlineData("https://www.github.com/org/repo", "github.com")]
    [InlineData("WWW.Example.COM/path", "example.com")]
    [InlineData("https://api.example.com:8443/v1/items?page=2&sort=asc#top", "api.example.com")]
    [InlineData("  http://www.sub.domain.org:8080/search?q=winstickies  ", "sub.domain.org")]
    public void ExtractDomain_ValidUrls_ReturnsNormalizedHost(string rawUrl, string expectedDomain)
    {
        var domain = ContextMatcher.ExtractDomain(rawUrl);

        Assert.Equal(expectedDomain, domain);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://")]
    [InlineData("://missing-scheme.com")]
    [InlineData("http://[invalid-host")]
    [InlineData("not a valid url")]
    [InlineData("file:///C:/Users/demo/notes.md")]
    public void ExtractDomain_EmptyOrInvalidUrls_ReturnsNull(string? rawUrl)
    {
        var domain = ContextMatcher.ExtractDomain(rawUrl);

        Assert.Null(domain);
    }

    [Fact]
    public void MatchesByPriority_FullHierarchy_UrlFilePathDomainWindowTitleApp()
    {
        var matcher = new ContextMatcher();
        var timestamp = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        var appNote = CreateNoteWithLink("n-app", ContextLinkType.App, "code.exe", timestamp);
        var titleNote = CreateNoteWithLink("n-title", ContextLinkType.WindowTitle, "WinStickies", timestamp);
        var domainNote = CreateNoteWithLink("n-domain", ContextLinkType.Domain, "github.com", timestamp);
        var fileNote = CreateNoteWithLink("n-file", ContextLinkType.FilePath, @"C:\Projects\WinStickies\README.md", timestamp);
        var urlNote = CreateNoteWithLink("n-url", ContextLinkType.Url, "https://github.com/org/winstickies", timestamp);

        var context = new ActiveContext(
            ProcessName: "Code",
            ExecutablePath: @"C:\Program Files\Microsoft VS Code\Code.exe",
            WindowTitle: "README.md - WinStickies - Visual Studio Code",
            Url: "https://github.com/org/winstickies/issues/7",
            Domain: "github.com",
            FilePath: @"C:\Projects\WinStickies\README.md",
            CapturedAtUtc: timestamp);

        var matches = matcher.MatchNotes([appNote, titleNote, domainNote, fileNote, urlNote], context);

        Assert.Equal(5, matches.Count);
        Assert.Collection(
            matches,
            m => { Assert.Equal("n-url", m.Note.Id); Assert.Equal(100, m.Score); },
            m => { Assert.Equal("n-file", m.Note.Id); Assert.Equal(95, m.Score); },
            m => { Assert.Equal("n-domain", m.Note.Id); Assert.Equal(70, m.Score); },
            m => { Assert.Equal("n-title", m.Note.Id); Assert.Equal(50, m.Score); },
            m => { Assert.Equal("n-app", m.Note.Id); Assert.Equal(30, m.Score); });
    }

    [Fact]
    public void MatchNotes_ExcludesArchivedNotes()
    {
        var matcher = new ContextMatcher();

        var activeNote = CreateNoteWithLink("n-active", ContextLinkType.App, "chrome.exe");
        var archivedNote = CreateNoteWithLink("n-archived", ContextLinkType.App, "chrome.exe");
        archivedNote.IsArchived = true;

        var context = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: null,
            WindowTitle: "Google Chrome",
            Url: null,
            Domain: null,
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([activeNote, archivedNote], context);

        var match = Assert.Single(matches);
        Assert.Equal("n-active", match.Note.Id);
    }

    [Fact]
    public void MatchNotes_ExcludesNotesWithoutContextLinks()
    {
        var matcher = new ContextMatcher();
        var unlinkedNote = new StickyNote { Id = "n-unlinked", Title = "Suelta" };
        var context = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: null,
            WindowTitle: "GitHub",
            Url: "https://github.com",
            Domain: "github.com",
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([unlinkedNote], context);

        Assert.Empty(matches);
    }

    [Theory]
    [InlineData("github.com", "github.com")]
    [InlineData("docs.github.com", "github.com")]
    [InlineData("a.b.github.com", "github.com")]
    [InlineData("DOCS.GITHUB.COM", "github.com")]
    public void MatchNotes_DomainMatchesExactAndSubdomains(string activeDomain, string linkDomain)
    {
        var matcher = new ContextMatcher();
        var note = CreateNoteWithLink("n-domain", ContextLinkType.Domain, linkDomain);
        var context = new ActiveContext(
            ProcessName: "msedge",
            ExecutablePath: null,
            WindowTitle: "Docs",
            Url: $"https://{activeDomain}/guide",
            Domain: activeDomain,
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([note], context);

        var match = Assert.Single(matches);
        Assert.Equal(70, match.Score);
    }

    [Theory]
    [InlineData("notgithub.com", "github.com")]
    [InlineData("mygithub.com", "github.com")]
    [InlineData("github.com.evil.org", "github.com")]
    public void MatchNotes_DomainDoesNotMatchFalseSuffixes(string activeDomain, string linkDomain)
    {
        var matcher = new ContextMatcher();
        var note = CreateNoteWithLink("n-domain", ContextLinkType.Domain, linkDomain);
        var context = new ActiveContext(
            ProcessName: "msedge",
            ExecutablePath: null,
            WindowTitle: "Other site",
            Url: $"https://{activeDomain}/",
            Domain: activeDomain,
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([note], context);

        Assert.Empty(matches);
    }

    [Theory]
    [InlineData("Code.exe", "code", 30)]
    [InlineData("code", "Code.exe", 30)]
    [InlineData("CHROME.EXE", "chrome.exe", 30)]
    [InlineData("  notepad.exe  ", "Notepad", 30)]
    [InlineData("Code.exe", "vscode", 0)]
    public void ScoreLink_AppNormalizesExeSuffixAndCase(string matchValue, string processName, int expectedScore)
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.App,
            MatchValue = matchValue
        };
        var context = new ActiveContext(
            ProcessName: processName,
            ExecutablePath: null,
            WindowTitle: string.Empty,
            Url: null,
            Domain: null,
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var score = ContextMatcher.ScoreLink(link, context);

        Assert.Equal(expectedScore, score);
    }

    [Fact]
    public void MatchNotes_EmptyContext_ReturnsEmptyList()
    {
        var matcher = new ContextMatcher();
        var notes = new[]
        {
            CreateNoteWithLink("n-app", ContextLinkType.App, "code.exe"),
            CreateNoteWithLink("n-domain", ContextLinkType.Domain, "github.com"),
            CreateNoteWithLink("n-url", ContextLinkType.Url, "https://github.com/org/repo")
        };

        var matches = matcher.MatchNotes(notes, ActiveContext.Empty);

        Assert.Empty(matches);
    }

    [Fact]
    public void MatchNotes_TiedScores_OrdersByUpdatedAtUtcDescending()
    {
        var matcher = new ContextMatcher();
        var baseTime = new DateTime(2026, 5, 10, 10, 0, 0, DateTimeKind.Utc);

        var oldest = CreateNoteWithLink("n-oldest", ContextLinkType.App, "code.exe", baseTime.AddMinutes(-20));
        var newest = CreateNoteWithLink("n-newest", ContextLinkType.App, "code.exe", baseTime);
        var middle = CreateNoteWithLink("n-middle", ContextLinkType.App, "code.exe", baseTime.AddMinutes(-5));

        var context = new ActiveContext(
            ProcessName: "code",
            ExecutablePath: null,
            WindowTitle: "VS Code",
            Url: null,
            Domain: null,
            FilePath: null,
            CapturedAtUtc: baseTime);

        var matches = matcher.MatchNotes([oldest, middle, newest], context);

        Assert.Equal(3, matches.Count);
        Assert.Equal("n-newest", matches[0].Note.Id);
        Assert.Equal("n-middle", matches[1].Note.Id);
        Assert.Equal("n-oldest", matches[2].Note.Id);
    }

    [Fact]
    public void MatchNotes_MultipleLinksOnSameNote_SelectsHighestScore()
    {
        var matcher = new ContextMatcher();
        var note = CreateNoteWithLink("n-multi", ContextLinkType.App, "chrome.exe");
        note.ContextLinks.Add(new NoteContextLink
        {
            NoteId = note.Id,
            LinkType = ContextLinkType.Domain,
            MatchValue = "github.com",
            DisplayLabel = "github.com"
        });
        note.ContextLinks.Add(new NoteContextLink
        {
            NoteId = note.Id,
            LinkType = ContextLinkType.Url,
            MatchValue = "https://github.com/org/repo/pull/10",
            DisplayLabel = "PR #10"
        });

        var context = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: null,
            WindowTitle: "PR #10",
            Url: "https://github.com/org/repo/pull/10/files",
            Domain: "github.com",
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var matches = matcher.MatchNotes([note], context);

        var match = Assert.Single(matches);
        Assert.Equal(100, match.Score);
        Assert.Equal(ContextLinkType.Url, match.MatchedLink.LinkType);
    }

    [Fact]
    public void ScoreLink_UrlNormalizesTrailingSlashAndMatchesPrefix()
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.Url,
            MatchValue = "https://github.com/org/repo/"
        };

        var exactContext = new ActiveContext("chrome", null, "Repo", "https://github.com/org/repo", "github.com", null, DateTime.UtcNow);
        var childContext = new ActiveContext("chrome", null, "Issues", "https://github.com/org/repo/issues/5", "github.com", null, DateTime.UtcNow);
        var otherContext = new ActiveContext("chrome", null, "Other", "https://gitlab.com/org/repo", "gitlab.com", null, DateTime.UtcNow);

        Assert.Equal(100, ContextMatcher.ScoreLink(link, exactContext));
        Assert.Equal(100, ContextMatcher.ScoreLink(link, childContext));
        Assert.Equal(0, ContextMatcher.ScoreLink(link, otherContext));
    }

    [Theory]
    [InlineData("https://example.com/foo", "https://example.com/foo", 100)]
    [InlineData("https://example.com/foo", "https://example.com/foo/", 100)]
    [InlineData("https://example.com/foo", "https://example.com/foo/bar", 100)]
    [InlineData("https://example.com/foo", "https://example.com/foo?tab=1", 100)]
    [InlineData("https://example.com/foo", "https://example.com/foo#section", 100)]
    [InlineData("https://example.com/foo", "https://example.com/foobar", 0)]
    [InlineData("https://example.com/foo", "https://example.com/foo-bar", 0)]
    [InlineData("https://example.com", "https://example.com/page", 100)]
    [InlineData("https://example.com", "https://example.com?q=1", 100)]
    [InlineData("https://example.com", "https://example.com#top", 100)]
    [InlineData("https://example.com", "https://example.com.evil.org", 0)]
    [InlineData("https://example.com", "https://example.com.evil.org/login", 0)]
    public void ScoreLink_UrlPrefixRespectsBoundaries(string targetUrl, string activeUrl, int expectedScore)
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.Url,
            MatchValue = targetUrl
        };
        var context = new ActiveContext("chrome", null, "Page", activeUrl, ContextMatcher.ExtractDomain(activeUrl), null, DateTime.UtcNow);

        Assert.Equal(expectedScore, ContextMatcher.ScoreLink(link, context));
    }

    [Fact]
    public void ScoreLink_FilePathMatchesCaseInsensitiveWithTrimming()
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.FilePath,
            MatchValue = @"  C:\Projects\WinStickies\README.md  "
        };

        var matchingContext = new ActiveContext("code", null, "README.md", null, null, @"c:\projects\winstickies\readme.md", DateTime.UtcNow);
        var differentContext = new ActiveContext("code", null, "AGENTS.md", null, null, @"C:\Projects\WinStickies\AGENTS.md", DateTime.UtcNow);

        Assert.Equal(95, ContextMatcher.ScoreLink(link, matchingContext));
        Assert.Equal(0, ContextMatcher.ScoreLink(link, differentContext));
    }

    [Theory]
    [InlineData(@"C:\Docs\Informe.docx", "Informe.docx", 85)]
    [InlineData("Informe.docx", @"C:\Docs\Informe.docx", 85)]
    [InlineData(@"C:\Docs\Proyecto.xlsx", "proyecto.xlsx", 85)]
    [InlineData(@"C:\Docs\Informe.docx", @"D:\Otros\Informe.docx", 0)]
    [InlineData(@"C:\Docs\Carpeta", "Carpeta", 0)]
    [InlineData(@"C:\Docs\Informe.docx", "Otro.docx", 0)]
    public void ScoreLink_FilePathFallsBackToFileNameWhenOneSideHasNoDirectory(string linkPath, string activePath, int expectedScore)
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.FilePath,
            MatchValue = linkPath
        };
        var context = new ActiveContext("winword", null, "Informe", null, null, activePath, DateTime.UtcNow);

        Assert.Equal(expectedScore, ContextMatcher.ScoreLink(link, context));
    }

    [Fact]
    public void ScoreLink_WindowTitleMatchesSubstringCaseInsensitive()
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.WindowTitle,
            MatchValue = "pull request"
        };

        var matchingContext = new ActiveContext("msedge", null, "Review Pull Request #99 - Edge", null, null, null, DateTime.UtcNow);
        var nonMatchingContext = new ActiveContext("msedge", null, "Settings - Edge", null, null, null, DateTime.UtcNow);

        Assert.Equal(50, ContextMatcher.ScoreLink(link, matchingContext));
        Assert.Equal(0, ContextMatcher.ScoreLink(link, nonMatchingContext));
    }

    [Fact]
    public void ScoreLink_BlankMatchValue_ReturnsZero()
    {
        var link = new NoteContextLink
        {
            LinkType = ContextLinkType.Domain,
            MatchValue = "   "
        };
        var context = new ActiveContext("chrome", null, "GitHub", "https://github.com", "github.com", @"C:\a.txt", DateTime.UtcNow);

        Assert.Equal(0, ContextMatcher.ScoreLink(link, context));
    }

    [Theory]
    [InlineData("Pull Request #42 - Google Chrome - Profile 1", "Pull Request #42")]
    [InlineData("GitHub - Work - Microsoft Edge - 142 MB", "GitHub - Work")]
    [InlineData("Docs - Microsoft\u200B Edge - Memory usage: 200 MB", "Docs")]
    [InlineData("Docs - Brave - Uso de memoria: 1.2 GB", "Docs")]
    [InlineData("Docs - Arc - Perfil 2", "Docs")]
    [InlineData("Docs - Profile 1 - Microsoft Edge", "Docs")]
    [InlineData("Plain Title - Google Chrome", "Plain Title - Google Chrome")]
    [InlineData("GitHub - Profile - Google Chrome", "GitHub - Profile - Google Chrome")]
    [InlineData("Report - Q3 - 2025", "Report - Q3 - 2025")]
    [InlineData("Invoice - ACME - 2026", "Invoice - ACME - 2026")]
    [InlineData("   Trimmed Title   ", "Trimmed Title")]
    [InlineData("   ", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void CleanBrowserWindowTitle_StripsTrailingProfileOrMemorySuffixes(string? input, string expected)
    {
        var cleaned = ContextMatcher.CleanBrowserWindowTitle(input);

        Assert.Equal(expected, cleaned);
    }

    [Fact]
    public void ActiveContext_DisplayTitle_FallsBackFromWindowTitleToDomainToProcessName()
    {
        var withTitle = new ActiveContext("msedge", null, "  GitHub PR  ", "https://github.com", "github.com", null, DateTime.UtcNow);
        var withDomain = new ActiveContext("msedge", null, "   ", "https://github.com", "github.com", null, DateTime.UtcNow);
        var withProcess = new ActiveContext("notepad", null, "", null, null, null, DateTime.UtcNow);

        Assert.Equal("GitHub PR", withTitle.DisplayTitle);
        Assert.Equal("github.com", withDomain.DisplayTitle);
        Assert.Equal("notepad", withProcess.DisplayTitle);
        Assert.Equal(string.Empty, ActiveContext.Empty.DisplayTitle);
    }

    [Fact]
    public void BuildSourceLink_PrefersValidHttpUrlWithCleanedTitleAndIcon()
    {
        var context = new ActiveContext(
            ProcessName: "msedge",
            ExecutablePath: @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            WindowTitle: "PR #42 - WinStickies - Microsoft\u200B Edge - Memory usage: 185 MB",
            Url: "https://github.com/org/winstickies/pull/42",
            Domain: "github.com",
            FilePath: @"C:\ignored.txt",
            CapturedAtUtc: DateTime.UtcNow,
            IconBase64: "edge-icon-b64");

        var link = ContextMatcher.BuildSourceLink("note-1", context);

        Assert.Equal("note-1", link.NoteId);
        Assert.Equal(ContextLinkType.Url, link.LinkType);
        Assert.Equal("https://github.com/org/winstickies/pull/42", link.MatchValue);
        Assert.Equal("PR #42 - WinStickies", link.DisplayLabel);
        Assert.Equal("edge-icon-b64", link.IconBase64);
    }

    [Fact]
    public void BuildSourceLink_UrlWithoutWindowTitleFallsBackToDomainThenUrl()
    {
        var withDomain = new ActiveContext("chrome", null, "", "https://docs.microsoft.com/dotnet", "docs.microsoft.com", null, DateTime.UtcNow, "icon1");
        var withoutDomain = new ActiveContext("chrome", null, "", "http://localhost:5000/app", null, null, DateTime.UtcNow, "icon2");

        var link1 = ContextMatcher.BuildSourceLink("n1", withDomain);
        var link2 = ContextMatcher.BuildSourceLink("n2", withoutDomain);

        Assert.Equal(ContextLinkType.Url, link1.LinkType);
        Assert.Equal("docs.microsoft.com", link1.DisplayLabel);
        Assert.Equal("icon1", link1.IconBase64);

        Assert.Equal(ContextLinkType.Url, link2.LinkType);
        Assert.Equal("http://localhost:5000/app", link2.DisplayLabel);
        Assert.Equal("icon2", link2.IconBase64);
    }

    [Fact]
    public void BuildSourceLink_FallsBackToFilePathWhenNoHttpUrl()
    {
        var withTitle = new ActiveContext("winword", null, "Informe.docx - Word", "edge://settings", null, @"C:\Docs\Informe.docx", DateTime.UtcNow, "word-icon");
        var withoutTitle = new ActiveContext("winword", null, "", null, null, @"C:\Docs\Informe.docx", DateTime.UtcNow, "word-icon");

        var link1 = ContextMatcher.BuildSourceLink("n1", withTitle);
        var link2 = ContextMatcher.BuildSourceLink("n2", withoutTitle);

        Assert.Equal(ContextLinkType.FilePath, link1.LinkType);
        Assert.Equal(@"C:\Docs\Informe.docx", link1.MatchValue);
        Assert.Equal("Informe.docx - Word", link1.DisplayLabel);
        Assert.Equal("word-icon", link1.IconBase64);

        Assert.Equal(ContextLinkType.FilePath, link2.LinkType);
        Assert.Equal("Informe.docx", link2.DisplayLabel);
    }

    [Fact]
    public void BuildSourceLink_FallsBackToAppWhenNoUrlOrFilePath()
    {
        var withTitle = new ActiveContext("slack", null, "#general - Slack", null, null, null, DateTime.UtcNow, "slack-icon");
        var withoutTitle = new ActiveContext("slack", null, "", null, null, null, DateTime.UtcNow, "slack-icon");

        var link1 = ContextMatcher.BuildSourceLink("n1", withTitle);
        var link2 = ContextMatcher.BuildSourceLink("n2", withoutTitle);

        Assert.Equal(ContextLinkType.App, link1.LinkType);
        Assert.Equal("slack", link1.MatchValue);
        Assert.Equal("#general - Slack", link1.DisplayLabel);
        Assert.Equal("slack-icon", link1.IconBase64);

        Assert.Equal(ContextLinkType.App, link2.LinkType);
        Assert.Equal("slack", link2.DisplayLabel);
    }

    [Fact]
    public void ScoreLink_MatchesCleanedBrowserWindowTitleWhenUrlNotYetExtracted()
    {
        var sourceContext = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: null,
            WindowTitle: "Design Doc - Google Chrome - Profile 2",
            Url: "https://docs.example.com/design",
            Domain: "docs.example.com",
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        var link = ContextMatcher.BuildSourceLink("n1", sourceContext);

        // Before UIA completes URL extraction, fast context has WindowTitle without Url
        var fastContext = new ActiveContext(
            ProcessName: "chrome",
            ExecutablePath: null,
            WindowTitle: "Design Doc - Google Chrome - Memory usage 190 MB",
            Url: null,
            Domain: null,
            FilePath: null,
            CapturedAtUtc: DateTime.UtcNow);

        Assert.True(ContextMatcher.ScoreLink(link, fastContext) > 0);
        Assert.Equal(100, ContextMatcher.ScoreLink(link, sourceContext));
    }

    private static StickyNote CreateNoteWithLink(
        string id,
        ContextLinkType linkType,
        string matchValue,
        DateTime? updatedAtUtc = null)
    {
        var note = new StickyNote
        {
            Id = id,
            Title = id,
            UpdatedAtUtc = updatedAtUtc ?? DateTime.UtcNow
        };
        note.ContextLinks.Add(new NoteContextLink
        {
            NoteId = id,
            LinkType = linkType,
            MatchValue = matchValue,
            DisplayLabel = matchValue
        });
        return note;
    }
}
