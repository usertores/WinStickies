using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.Core.Tests;

public sealed class PrivacyAndContextTests
{
    private static ActiveContext MakeContext(
        string processName = "chrome",
        string? executablePath = null,
        string windowTitle = "GitHub - Google Chrome",
        string? url = null,
        string? domain = null,
        string? filePath = null) =>
        new(
            ProcessName: processName,
            ExecutablePath: executablePath,
            WindowTitle: windowTitle,
            Url: url,
            Domain: domain,
            FilePath: filePath,
            CapturedAtUtc: DateTime.UtcNow);

    [Theory]
    [InlineData("1password")]
    [InlineData("1Password.exe")]
    [InlineData("KEEPASS")]
    [InlineData("KeePassXC.exe")]
    [InlineData("bitwarden")]
    [InlineData("LastPass.exe")]
    [InlineData("dashlane")]
    public void DefaultExcludedApps_ExcludesPasswordManagersRegardlessOfCaseOrExe(string processName)
    {
        var filter = new PrivacyFilter();
        var ctx = MakeContext(processName: processName, windowTitle: "Vault");

        Assert.True(filter.IsExcluded(ctx));
    }

    [Fact]
    public void ExcludedApps_MatchesWithAndWithoutExeAndViaExecutablePath()
    {
        var filter = new PrivacyFilter(excludedApps: ["SecretApp.exe", "MyVault"]);

        Assert.True(filter.IsExcluded(MakeContext(processName: "secretapp")));
        Assert.True(filter.IsExcluded(MakeContext(processName: "SECRETAPP.EXE")));
        Assert.True(filter.IsExcluded(MakeContext(processName: "myvault.exe")));
        Assert.True(filter.IsExcluded(MakeContext(
            processName: "launcher",
            executablePath: @"C:\Program Files\MyVault\MyVault.exe",
            windowTitle: "MyVault")));

        Assert.False(filter.IsExcluded(MakeContext(processName: "code", windowTitle: "Program.cs - Visual Studio Code")));
        // Explicitly overriding excludedApps replaces defaults
        Assert.False(filter.IsExcluded(MakeContext(processName: "1password", windowTitle: "1Password")));
    }

    [Theory]
    [InlineData("mybank.com", "mybank.com", null, true)]
    [InlineData("mybank.com", "portal.mybank.com", null, true)]
    [InlineData("mybank.com", "a.b.mybank.com", null, true)]
    [InlineData("MYBANK.COM", "Sub.MyBank.com", null, true)]
    [InlineData("https://www.mybank.com/login", "app.mybank.com", null, true)]
    [InlineData("*.mybank.com", "auth.mybank.com", null, true)]
    [InlineData("mybank.com", null, "https://secure.mybank.com/account", true)]
    [InlineData("mybank.com", "notmybank.com", null, false)]
    [InlineData("mybank.com", "github.com", null, false)]
    public void ExcludedDomains_MatchesExactAndSubdomainsWithoutFalsePositives(
        string ruleDomain,
        string? contextDomain,
        string? contextUrl,
        bool expectedExcluded)
    {
        var filter = new PrivacyFilter(excludedApps: [], excludedDomains: [ruleDomain]);
        var ctx = MakeContext(
            processName: "msedge",
            windowTitle: "Portal - Microsoft Edge",
            url: contextUrl,
            domain: contextDomain);

        Assert.Equal(expectedExcluded, filter.IsExcluded(ctx));
    }

    [Theory]
    [InlineData("Banco - [InPrivate] - Microsoft Edge", true)]
    [InlineData("Nueva pestaña - Google Chrome (Incognito)", true)]
    [InlineData("Nueva pestaña - Google Chrome (Incógnito)", true)]
    [InlineData("Mozilla Firefox (Private Browsing)", true)]
    [InlineData("Mozilla Firefox (Navegación privada)", true)]
    [InlineData("Brave - Private Window", true)]
    [InlineData("Opera - Ventana privada", true)]
    [InlineData("Pull Request #12 - Google Chrome", false)]
    public void PrivateBrowsingWindows_RespectsIgnoreFlag(string windowTitle, bool isPrivateTitle)
    {
        var strictFilter = new PrivacyFilter(excludedApps: [], excludedDomains: [], ignorePrivateBrowsingWindows: true);
        var permissiveFilter = new PrivacyFilter(excludedApps: [], excludedDomains: [], ignorePrivateBrowsingWindows: false);

        var ctx = MakeContext(processName: "chrome", windowTitle: windowTitle);

        Assert.Equal(isPrivateTitle, strictFilter.IsExcluded(ctx));
        Assert.False(permissiveFilter.IsExcluded(ctx));
    }

    [Theory]
    [InlineData("code", "Incognito mode notes.md - Visual Studio Code")]
    [InlineData("notepad", "InPrivate checklist.txt - Notepad")]
    [InlineData("winword", "Private Browsing spec.docx - Microsoft Word")]
    [InlineData("obsidian", "Ventana privada - Obsidian")]
    public void PrivateBrowsingMarkers_DoNotExcludeNonBrowserProcesses(string processName, string windowTitle)
    {
        var filter = new PrivacyFilter(excludedApps: [], excludedDomains: [], ignorePrivateBrowsingWindows: true);
        var ctx = MakeContext(processName: processName, windowTitle: windowTitle);

        Assert.False(filter.IsExcluded(ctx));
    }

    [Theory]
    [InlineData("msedge", "Banco - [InPrivate] - Microsoft Edge")]
    [InlineData("firefox.exe", "Mozilla Firefox (Private Browsing)")]
    [InlineData("brave", "Brave - Private Window")]
    [InlineData("opera", "Opera - Ventana privada")]
    public void PrivateBrowsingMarkers_StillExcludeKnownBrowserProcesses(string processName, string windowTitle)
    {
        var filter = new PrivacyFilter(excludedApps: [], excludedDomains: [], ignorePrivateBrowsingWindows: true);
        var ctx = MakeContext(processName: processName, windowTitle: windowTitle);

        Assert.True(filter.IsExcluded(ctx));
    }

    [Fact]
    public void IsExcluded_ReturnsFalseForEmptyContext()
    {
        var filter = new PrivacyFilter();

        Assert.False(filter.IsExcluded(ActiveContext.Empty));
    }

    [Fact]
    public void ParseListAndSerializeList_HandleCommasNewlinesWhitespaceAndDuplicates()
    {
        Assert.Empty(PrivacyFilter.ParseList(null));
        Assert.Empty(PrivacyFilter.ParseList("   \r\n ,  "));

        var parsed = PrivacyFilter.ParseList(" 1password.exe, keepass\r\nBitwarden\n1PASSWORD.EXE , , dashlane ");

        Assert.Equal(["1password.exe", "keepass", "Bitwarden", "dashlane"], parsed);

        var serialized = PrivacyFilter.SerializeList([" 1password ", "", "keepass", "1PASSWORD", "bitwarden"]);
        Assert.Equal("1password, keepass, bitwarden", serialized);

        var roundTrip = PrivacyFilter.ParseList(serialized);
        Assert.Equal(["1password", "keepass", "bitwarden"], roundTrip);
    }

    [Fact]
    public void UpdateRules_ReplacesActiveRulesSafely()
    {
        var filter = new PrivacyFilter(
            excludedApps: ["keepass"],
            excludedDomains: ["bank.example"],
            ignorePrivateBrowsingWindows: true);

        var keepassCtx = MakeContext(processName: "keepass", windowTitle: "KeePass");
        var slackCtx = MakeContext(processName: "slack", windowTitle: "Slack");
        var bankCtx = MakeContext(processName: "chrome", windowTitle: "Bank", domain: "login.bank.example");
        var mailCtx = MakeContext(processName: "chrome", windowTitle: "Mail", domain: "mail.corp.local");
        var privateCtx = MakeContext(processName: "msedge", windowTitle: "Docs - InPrivate - Microsoft Edge");

        Assert.True(filter.IsExcluded(keepassCtx));
        Assert.False(filter.IsExcluded(slackCtx));
        Assert.True(filter.IsExcluded(bankCtx));
        Assert.False(filter.IsExcluded(mailCtx));
        Assert.True(filter.IsExcluded(privateCtx));

        filter.UpdateRules(
            excludedApps: ["slack.exe"],
            excludedDomains: ["corp.local"],
            ignorePrivateBrowsingWindows: false);

        Assert.False(filter.IsExcluded(keepassCtx));
        Assert.True(filter.IsExcluded(slackCtx));
        Assert.False(filter.IsExcluded(bankCtx));
        Assert.True(filter.IsExcluded(mailCtx));
        Assert.False(filter.IsExcluded(privateCtx));
    }

    [Fact]
    public void UpdateRules_IsThreadSafeUnderConcurrentReads()
    {
        var filter = new PrivacyFilter();
        var ctx = MakeContext(processName: "bitwarden", windowTitle: "Bitwarden", domain: "vault.bitwarden.com");

        Parallel.For(0, 200, i =>
        {
            if (i % 2 == 0)
            {
                filter.UpdateRules(["bitwarden"], ["bitwarden.com"], ignorePrivateBrowsingWindows: true);
            }
            else
            {
                _ = filter.IsExcluded(ctx);
            }
        });

        Assert.True(filter.IsExcluded(ctx));
    }
}
