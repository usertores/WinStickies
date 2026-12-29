using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Core.Services;

namespace WinStickies.Core.Tests;

public sealed class NotePlacementTests : IDisposable
{
    private static readonly DisplayArea Laptop = new("LEN40BA", 0, 0, 1920, 1200, 120);
    private static readonly DisplayArea External = new("DEL40F3", 1920, -200, 4480, 1240, 96);
    private static readonly string Docked = DisplayArrangement.Describe([Laptop, External]);
    private static readonly string Undocked = DisplayArrangement.Describe([Laptop]);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "WinStickies_PlacementTests_" + Guid.NewGuid().ToString("N"));
    private readonly NoteRepository _notes;

    public NotePlacementTests()
    {
        var db = new DatabaseInitializer(_tempDir);
        db.Initialize();
        _notes = new NoteRepository(db);
    }

    public void Dispose()
    {
        DatabaseInitializer.ClearAllPools();
        Directory.Delete(_tempDir, recursive: true);
    }

    private static NotePlacement At(string arrangement, int x, int y = 100) => new(arrangement, x, y, 300, 320);

    [Fact]
    public void Describe_IgnoresTheOrderOfTheDisplays_AndCanBeParsedBack()
    {
        Assert.Equal(Docked, DisplayArrangement.Describe([External, Laptop]));
        Assert.Equal([External, Laptop], DisplayArrangement.Parse(Docked));
        Assert.Empty(DisplayArrangement.Parse(string.Empty));
    }

    [Fact]
    public void Resolve_ReturnsTheNoteToTheDisplayThatCameBack()
    {
        var home = At(Docked, 3000);
        Assert.Equal(home, DisplayArrangement.Resolve([At(Undocked, 1500), home], Docked));
    }

    [Fact]
    public void Resolve_LeavesTheNoteWhereWindowsPutIt_WhenItsDisplayIsGoneAndNothingWasSaved()
    {
        Assert.Null(DisplayArrangement.Resolve([At(Docked, 3000)], Undocked));
        Assert.Null(DisplayArrangement.Resolve([], Undocked));
        Assert.Null(DisplayArrangement.Resolve([At(Docked, 3000)], string.Empty));
    }

    [Fact]
    public void Resolve_KeepsTheLatestPlace_WhenTheNoteStaysOnADisplayThatIsStillThere()
    {
        var moved = At(Docked, 900);
        Assert.Equal(moved, DisplayArrangement.Resolve([moved], Undocked));
        Assert.Equal(moved, DisplayArrangement.Resolve([moved, At(Undocked, 50)], Undocked));

        var movedUndocked = At(Undocked, 700);
        Assert.Equal(movedUndocked, DisplayArrangement.Resolve([movedUndocked, At(Docked, 50)], Docked));
    }

    [Fact]
    public void Resolve_RestoresThePlace_AfterATemporaryResolutionChange()
    {
        var lowResolution = DisplayArrangement.Describe([Laptop with { Right = 1280, Bottom = 720 }]);
        var original = At(Undocked, 1500, 900);
        Assert.Equal(original, DisplayArrangement.Resolve([At(lowResolution, 900, 400), original], Undocked));
    }

    [Fact]
    public void Placements_AreStoredPerArrangement_NewestFirst_AndGoWithTheNote()
    {
        var note = new StickyNote();
        _notes.Upsert(note);
        _notes.SavePlacement(note.Id, At(Docked, 3000));
        Thread.Sleep(2);
        _notes.SavePlacement(note.Id, At(Undocked, 200));
        Thread.Sleep(2);
        _notes.SavePlacement(note.Id, At(Docked, 3100, -50));

        Assert.Equal([At(Docked, 3100, -50), At(Undocked, 200)], _notes.GetPlacements(note.Id));

        _notes.Delete(note.Id);
        Assert.Empty(_notes.GetPlacements(note.Id));
        _notes.SavePlacement(note.Id, At(Docked, 1));
        Assert.Empty(_notes.GetPlacements(note.Id));
    }
}
