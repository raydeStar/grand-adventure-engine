using GAE.Engine.WorldForge;

namespace GAE.Integration.Tests;

internal static class ArrivalAnchorCorpus
{
    private const string Department = "Department of Downward Mobility";
    private const string Soundings = "Soundings of Arum";

    internal static readonly ContactDraft[] Drafts =
    [
        Claim(Department, "culture", "shaft checks", "porters use echoes to check empty shafts"),
        Claim(Department, "culture", "found property", "clerks return found property anonymously through sliding drawers"),
        Claim(Department, "culture", "shadow exhibitions", "lost umbrellas enter a shadow exhibition"),
        Claim(Department, "event", "chime rehearsal", "a shift-change rehearsal warns workers about a false chime"),
        Claim(Department, "culture", "borrowed clocks", "borrowed clocks are left stopped at the hour they left"),
        Claim(Department, "fact", "kitchen deliveries", "food deliveries ride counterweights between kitchens"),
        Claim(Department, "fact", "singing receipts", "open windows make lost receipts sing"),
        Claim(Soundings, "culture", "quiet calls", "neighbors hang white cloths to ask for a quiet visit"),
        Claim(Soundings, "fact", "hollow headlands", "bell echoes identify hollow headlands"),
        Claim(Soundings, "culture", "survey signals", "survey crews exchange weather observations by folding colored flags"),
        Claim(Soundings, "fact", "drift seeds", "drift seeds gather where currents meet"),
        Claim(Soundings, "fact", "empty crab shells", "empty crab shells appear after a regular molt"),
        Claim(Soundings, "culture", "listening tubes", "coast crews dry listening tubes near warm kilns"),
        Claim(Soundings, "fact", "rock pools", "rock pools shelter fish carried there by the last storm"),
    ];

    internal static string Source(bool maritime)
        => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted",
            maritime ? "arum-setting-notes.md" : "department-setting-notes.md")).ReplaceLineEndings("\n").TrimEnd('\n');

    private static ContactDraft Claim(string subject, string kind, string predicate, string value)
        => new(kind, subject, predicate, value, $"Notes on the {subject} record that {value}.", false);
}
