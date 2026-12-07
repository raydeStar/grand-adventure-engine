namespace GAE.Engine.WorldForge;

/// <summary>The GM selects each optional system independently and supplies its bounded, campaign-specific policies.</summary>
public sealed record CampaignSystems
{
    public bool Achievements { get; init; }
    public bool LootBoxes { get; init; }
    public bool Audience { get; init; }
    public bool Sponsors { get; init; }
    public bool Broadcasts { get; init; }
    public bool Progression { get; init; }
    public string PlayProfile { get; init; } = "deployment";
    public int RewardBudget { get; init; } = 40;
    public ShowMilestone[] Milestones { get; init; } = [];
    public ShowPool[] Pools { get; init; } = [];
    public Dictionary<string, int> Interests { get; init; } = [];
    public ShowSponsor[] Patrons { get; init; } = [];
    public ShowPhase[] Phases { get; init; } = [];
    public string[] SafePlaces { get; init; } = [];
    public string Announcer { get; init; } = "The Announcer";
    public string AnnouncerVoice { get; init; } = "A precise commentator with an inconvenient sense of timing.";
    public bool AiFlavor { get; init; }
    public int SummaryEvery { get; init; } = 5;
    public string Advertisement { get; init; } = "";
}

/// <summary>Award at the listed distinct milestones, then optionally repeat beyond the last threshold.</summary>
public sealed record ShowMilestone(string Id, string Signal, int[] Thresholds, int RepeatEvery, int Cooldown,
    int Gold, string Title, string Description);
/// <summary>A themed container is earned independently of achievements. Weights select eligible rarities and prizes.</summary>
public sealed record ShowPool(string Id, string Theme, string Signal, int Every, ShowPrize[] Table);
public sealed record ShowPrize(string Rarity, int Weight, string Item, int Gold);
/// <summary>A sponsor's immutable offer carries its own interests, terms, active-play deadline and consequences.</summary>
public sealed record ShowSponsor(string Id, string Name, string Personality, string Interest, string Challenge,
    string Condition, int Count, int Window, int Gold, int MinimumPopularity = 0, int SuccessStanding = 2, int FailureStanding = -1);
public sealed record ShowPhase(string Id, string Name, int Deadline, string Checkpoint, int RequiredPlayers);
public sealed record ShowSettings(int Revision, CampaignSystems Systems);
public sealed record ShowCatalogItem(string Id, string Name, int Value, int RequiredLevel);
public sealed record ShowClockCommand(Guid Id, int Revision, string Action, int Ticks = 1);
public sealed record ShowProgress(int Revision, string Phase, int Tick, int Deadline, string? Checkpoint,
    int RequiredPlayers, int Gathered, bool Paused, bool Safe);
public sealed record ShowReveal(string Theme, string Rarity, string? Item, int Gold, Guid Receipt);
public sealed record ShowBox(Guid Id, string Theme, ShowReveal? Reveal);
public sealed record ShowOffer(Guid Id, string Sponsor, string Personality, string Challenge, string Condition,
    int Required, int Progress, int RemainingBeats, int Gold, string Status, int Standing);
public sealed record ShowMoment(string Signal, int Count, int Points);
public sealed record ShowNotice(Guid Id, string Kind, string Title, string Body, bool Shared, Guid Evidence);
public sealed record ShowAward(string Title, string Description, Guid Evidence);
public sealed record ShowPlayerView(bool Enabled, bool Audience, int Popularity, IReadOnlyList<ShowMoment> Interests,
    IReadOnlyList<ShowAward> Achievements, IReadOnlyList<ShowBox> Boxes, IReadOnlyList<ShowOffer> Offers,
    IReadOnlyList<ShowNotice> Notices, ShowProgress? Progress);
/// <summary>The system AI composes a title and a comic aside from safe fragments; none can assert an extra accomplishment.</summary>
public sealed record ShowCopy(string Office, string Prop, string Delivery, string? ProposedTitle = null, string? ProposedAside = null)
{
    public static IReadOnlyList<string> Offices { get; } = ["Comptroller", "Inspector", "Emergency Understudy", "Night Custodian", "Viscount", "Conservator"];
    public static IReadOnlyList<string> Props { get; } = ["Borrowed Thunder", "Premature Confetti", "Unlicensed Applause", "Elastic Dignity", "Ceremonial Toast", "Portable Silence"];
    public static IReadOnlyList<string> Deliveries { get; } = ["invoice", "wardrobe", "weather", "matinee"];
    public bool Valid => Offices.Contains(Office) && Props.Contains(Prop) && Deliveries.Contains(Delivery);
    public string Title => $"{Office} of {Prop}";
    public string Aside => Delivery switch
    {
        "invoice" => $"The studio will invoice the {Prop.ToLowerInvariant()} separately.",
        "wardrobe" => $"Wardrobe has nothing in {Prop.ToLowerInvariant()} this season.",
        "weather" => $"Tonight's forecast calls for scattered {Prop.ToLowerInvariant()}.",
        _ => $"The matinee performance features considerably less {Prop.ToLowerInvariant()}."
    };
}
public sealed record ShowCopyInput(string Voice, string Occasion, string VerifiedCaption);
/// <summary>Free-written announcer copy and its immutable factual caption for GM approval.</summary>
public sealed record ShowEditorial(Guid Id, Guid Evidence, string Kind, string Caption, string Title, string Description, string Decision);
