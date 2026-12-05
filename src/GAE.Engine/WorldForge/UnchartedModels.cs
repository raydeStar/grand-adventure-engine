namespace GAE.Engine.WorldForge;

/// <summary>Campaign instructions and examples that shape proposals for play.</summary>
public sealed record UnchartedPersonality(
    string Humor, string Absurdity, string Danger, string Pacing, string Surprise, string Agency, string Examples);

/// <summary>A human-authored fact that guides generation independently of source canon.</summary>
public sealed record UnchartedGmFact(string Id, string Subject, string Predicate, string Value);

/// <summary>The persistent description and provenance of one region, location, or sublocation.</summary>
public sealed record UnchartedPlace(
    string Id, string? ParentId, string Name, string Kind, string Description, string Provenance,
    IReadOnlyList<ContactCitation> CanonContext);

/// <summary>A stable inhabitant, object, or feature with a shared observable state.</summary>
public sealed record UnchartedEntity(string Id, string Kind, string Name, string Description, bool Active);

/// <summary>A discoverable route. Unknown destinations remain hidden until explored by this player.</summary>
public sealed record UnchartedPassage(string Name, string Access, bool Blocked, string? DestinationId, string? Destination);

/// <summary>An authenticated player's current view of the persistent graph.</summary>
public sealed record UnchartedScene(
    UnchartedPlace Place, int Version, IReadOnlyList<UnchartedEntity> Entities,
    IReadOnlyList<UnchartedPassage> Passages, IReadOnlyList<string> RecentEvents);

/// <summary>Binds a turn to an actor-supplied receipt ID and the scene the actor observed.</summary>
public sealed record UnchartedTurn(Guid ActionId, string SceneId, int ExpectedVersion, string Text);

/// <summary>A durable operation result. The live scene can be fetched separately after a retry.</summary>
public sealed record UnchartedResult(string Outcome, string Message, string SceneId, int Version, UnchartedCheck? Check = null);

/// <summary>Records a rule-driven check independently from model prose.</summary>
public sealed record UnchartedCheck(string Skill, int Total, int Difficulty, bool Success);

/// <summary>Identifies an already reachable place the model may propose connecting to.</summary>
public sealed record UnchartedLandmark(string Id, string Name, string Kind, string? ParentId);

/// <summary>Supplies public, reviewed evidence and nearby established geography to the proposal provider.</summary>
public sealed record UnchartedInput(
    string Action, string Target, string Voice, UnchartedPersonality Personality, UnchartedScene Scene,
    IReadOnlyList<UnchartedLandmark> Landmarks, IReadOnlyList<ContactChoice> Canon,
    IReadOnlyList<UnchartedGmFact> GmFacts, IReadOnlyList<string> Timeline, IReadOnlyList<string> AllowedOutcomes,
    IReadOnlyList<string> EstablishedPlaceNames);

/// <summary>An untrusted object or inhabitant proposal. The host supplies IDs and state.</summary>
public sealed record UnchartedEntityDraft(string Kind, string Name, string Description);

/// <summary>An untrusted proposal for one bounded expansion or a local consequence.</summary>
public sealed record UnchartedProposal(
    string Outcome, string Name, string Description, string Access, string ExistingPlaceId,
    IReadOnlyList<UnchartedEntityDraft> Entities);

/// <summary>Requests a new private preview or a revision without modifying campaign state.</summary>
public sealed record UnchartedOriginRequest(Guid RequestId, int ExpectedRevision, string Mode, string Description);

/// <summary>Lists the mechanical choices the engine permits for an origin.</summary>
public sealed record UnchartedOriginRules(IReadOnlyList<string> Items, IReadOnlyList<string> Skills, int Level);

/// <summary>Supplies the approved fictional setting and mechanical limits to the origin model.</summary>
public sealed record UnchartedOriginInput(
    string Mode, string Description, string Campaign, string Voice, UnchartedPersonality Personality,
    UnchartedOriginRules Rules, IReadOnlyList<ContactChoice> Evidence, IReadOnlyList<UnchartedGmFact> Facts,
    IReadOnlyList<string> Timeline, UnchartedOriginDraft? Previous, string Variation);

/// <summary>Proposes private starting circumstances. The engine validates possession and proficiency choices.</summary>
public sealed record UnchartedOriginDraft(
    string Name, string Background, string StartingPlace, string Circumstances, string Hook,
    IReadOnlyList<string> Possessions, IReadOnlyList<string> Proficiencies, IReadOnlyList<UnchartedEntityDraft> Entities);

/// <summary>Returns a validated draft, declined mechanical benefits, and its committed state.</summary>
public sealed record UnchartedOrigin(
    int Revision, UnchartedOriginDraft Draft, IReadOnlyList<string> DeclinedBenefits, bool Accepted, string? StartingPlaceId);

/// <summary>Reports whether the actor can still choose their starting circumstances.</summary>
public sealed record UnchartedOriginStatus(UnchartedOrigin? Origin, bool CanPreview);

/// <summary>Proposes fictional world changes without receiving database credentials or mutation tools.</summary>
public interface IUnchartedModel
{
    /// <summary>Proposes one consequence for an action using the supplied scene and eligible setting evidence.</summary>
    Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct);

    /// <summary>Proposes an origin without assigning engine-owned resources or opening a gameplay session.</summary>
    Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct);
}

/// <summary>The authenticated interface shared by transport adapters for exploratory turns.</summary>
public interface IUnchartedGameMaster
{
    /// <summary>Inspects the current place, inhabitants, and visible passages.</summary>
    Task<UnchartedScene> InspectAsync(string campaign, string actor, CancellationToken ct);

    /// <summary>Searches knowledge accessible to the current actor.</summary>
    Task<IReadOnlyList<ContactEntry>> SearchKnowledgeAsync(string campaign, string actor, string query, CancellationToken ct);

    /// <summary>Runs a validated natural-language turn, recording its mechanically committed outcome.</summary>
    Task<UnchartedResult> PlayAsync(string campaign, string actor, UnchartedTurn turn, CancellationToken ct);
}
