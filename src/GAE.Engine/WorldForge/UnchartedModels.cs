using GAE.Core.Models;
using System.Text.Json.Serialization;

namespace GAE.Engine.WorldForge;

/// <summary>Campaign instructions and examples that shape proposals for play.</summary>
public sealed record UnchartedPersonality(
    string Humor, string Absurdity, string Danger, string Pacing, string Surprise, string Agency, string Examples);

/// <summary>A human-authored fact that guides generation independently of source canon.</summary>
public sealed record UnchartedGmFact(string Id, string Subject, string Predicate, string Value);

/// <summary>The persistent description and provenance of one region, location, or sublocation.</summary>
public sealed record UnchartedPlace(
    string Id, string? ParentId, string Name, string Kind, string Description, string Provenance,
    IReadOnlyList<ContactCitation> CanonContext,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EncounterFocus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RequiresDiscovery = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ArrivalLeadEntityId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ArrivalAnchorId = null);

/// <summary>A stable inhabitant, object, or feature with a shared observable state.</summary>
public sealed record UnchartedEntity(string Id, string Kind, string Name, string Description, bool Active,
    int? Hp = null, int? MaxHp = null);

/// <summary>A discoverable route. Unknown destinations remain hidden until explored by this player.</summary>
public sealed record UnchartedPassage(string Name, string Access, bool Blocked, string? DestinationId, string? Destination,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Gatekeeper = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GateKind = null);

/// <summary>An authenticated player's current view of the persistent graph.</summary>
public sealed record UnchartedScene(
    UnchartedPlace Place, int Version, IReadOnlyList<UnchartedEntity> Entities,
    IReadOnlyList<UnchartedPassage> Passages, IReadOnlyList<string> RecentEvents,
    IReadOnlyList<string>? NearbyPlayers = null, UnchartedLandmark? Rendezvous = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<UnchartedAgenda>? Agendas = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<UnchartedFollowUp>? FollowUps = null);

/// <summary>An explorer's discovered clue and the known resident who can interpret it.</summary>
public sealed record UnchartedFollowUp(string Artifact, string Resident, string Place, string Command, bool Here, bool Confirmed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextPassage = null);

/// <summary>Shows a resident's outstanding or fulfilled objective and the local object that matters to it.</summary>
public sealed record UnchartedAgenda(string Npc, string Fixture, string Goal, string Stage);

/// <summary>Proposes an objective that can be carried out with entities in the same generated encounter.</summary>
public sealed record UnchartedAgendaDraft(string Npc, string Fixture, string Goal);

/// <summary>Gives a resident the current question and the details they can disclose.</summary>
public sealed record UnchartedDialogueInput(string Speaker, string Voice, UnchartedPersonality Personality,
    string Topic, IReadOnlyList<ContactChoice> Details, string SpeakerDescription = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? VoiceLine = null);

/// <summary>Selects a host-supplied detail and a delivery without authoring facts or effects.</summary>
public sealed record UnchartedDialogueChoice(string Detail, string Delivery);

/// <summary>Binds a turn to an actor-supplied receipt ID and the scene the actor observed.</summary>
public sealed record UnchartedTurn(Guid ActionId, string SceneId, int ExpectedVersion, string Text);

/// <summary>A durable operation result. The live scene can be fetched separately after a retry.</summary>
public sealed record UnchartedResult(string Outcome, string Message, string SceneId, int Version, UnchartedCheck? Check = null,
    IReadOnlyList<UnchartedRoll>? Rolls = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RoomAction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShowReveal? Reveal = null);

/// <summary>Records a rule-driven check independently from model prose.</summary>
public sealed record UnchartedCheck(string Skill, int Total, int Difficulty, bool Success);

/// <summary>Records the actual dice and modifiers applied by the host for an RPG operation.</summary>
public sealed record UnchartedRoll(
    string Purpose, string Expression, IReadOnlyList<int> Dice, int Modifier, int Total, int? Target, bool Success);

/// <summary>Private projection of the same persisted standard character used to resolve campaign turns.</summary>
public sealed record UnchartedSheet(string Name, string Background, string Ruleset, int Level, int Xp, int Gold,
    int Hp, int MaxHp, int Mp, int MaxMp, IReadOnlyDictionary<string, int> Attributes, IReadOnlyList<string> Proficiencies,
    IReadOnlyList<InventoryItem> Inventory, IReadOnlyList<InventoryItem> Equipped, IReadOnlyList<string>? Achievements = null);

/// <summary>Private GM controls for stopping AI play and preparing a human-led session.</summary>
public sealed record UnchartedGmControl(bool Paused, bool ReviewVictories, string Directive, string? Rendezvous);

/// <summary>Defines a concrete intervention for human review against the observed scene.</summary>
public sealed record UnchartedIntervention(Guid Id, string Kind, string Actor, string Place, int Version, string Target, bool Active);

/// <summary>Reports a durable review and its current disposition.</summary>
public sealed record UnchartedInterventionReview(UnchartedIntervention Intervention, string Status, string Author, string? Reviewer);

/// <summary>Shows an authorized GM the player's scene, character state, and pending threads.</summary>
public sealed record UnchartedDossierPlayer(string Actor, bool Paused, UnchartedScene Scene, UnchartedSheet? Sheet,
    UnchartedOrigin? Origin);

/// <summary>Projects the campaign state needed to run a tabletop handoff.</summary>
public sealed record UnchartedDossier(UnchartedGmControl Control, IReadOnlyList<UnchartedDossierPlayer> Players,
    IReadOnlyList<UnchartedLandmark> SharedLocations, IReadOnlyList<UnchartedInterventionReview> Reviews,
    IReadOnlyList<UnchartedJournalEntry> History);

/// <summary>Identifies the immutable rules and item-template snapshot selected for play.</summary>
public sealed record UnchartedRulesetBinding(string WorldId, string Revision);

/// <summary>Summarizes an active rules option for the GM's pre-launch review.</summary>
public sealed record UnchartedRulesetChoice(string WorldId, string Name, int StartingGold, IReadOnlyList<string> StartingItems);

/// <summary>Shows the pinned revision and whether a campaign can still change its world rules.</summary>
public sealed record UnchartedRulesetSelection(string WorldId, string? Revision, bool Locked, IReadOnlyList<UnchartedRulesetChoice> Choices);

/// <summary>Shows committed history visible to the requesting explorer.</summary>
public sealed record UnchartedJournalEntry(DateTimeOffset At, string Place, string Event,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ActionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Command = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedResult? Turn = null);

/// <summary>Identifies an already reachable place the model may propose connecting to.</summary>
public sealed record UnchartedLandmark(string Id, string Name, string Kind, string? ParentId);

/// <summary>Chooses a playable emphasis for a new place and the type of entity that can support it.</summary>
public sealed record UnchartedEncounterFocus(string Kind, string? EntityKind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PreferResolution = false)
{
    [JsonIgnore]
    public bool OffersControlledPassage => PreferResolution && Kind is "mechanism" or "resident" or "hazard";

    [JsonIgnore]
    public bool OffersArrivalClue => PreferResolution && Kind == "discovery";
}

/// <summary>Supplies public, reviewed evidence and nearby established geography to the proposal provider.</summary>
public sealed record UnchartedInput(
    string Action, string Target, string Voice, UnchartedPersonality Personality, UnchartedScene Scene,
    IReadOnlyList<UnchartedLandmark> Landmarks, IReadOnlyList<ContactChoice> Canon,
    IReadOnlyList<UnchartedGmFact> GmFacts, IReadOnlyList<string> Timeline, IReadOnlyList<string> AllowedOutcomes,
    IReadOnlyList<string> EstablishedPlaceNames, IReadOnlyList<UnchartedNarrativeNote>? NarrativeMemory = null,
    string? Dialogue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedEncounterFocus? EncounterFocus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<UnchartedKnownResident>? KnownResidents = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedRoomLead? RoomLead = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ContactChoice>? ArrivalAnchors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Correction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedProposal? PreviousProposal = null);

/// <summary>Describes an existing room entity and a currently supported action the explorer can choose.</summary>
public sealed record UnchartedRoomLead(string EntityId, string Name, string Command, string Context);

/// <summary>Identifies an eligible resident in a previously visited location.</summary>
public sealed record UnchartedKnownResident(string Id, string Name, string Place, string Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RoundTripSteps = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PriorClues = null);

/// <summary>Reminds proposals of recurring motifs, character motives and unresolved threads within the eligible viewpoint.</summary>
public sealed record UnchartedNarrativeNote(string Concept, string Joke, string Motive, string Consequence, string Thread, string Device);

/// <summary>An untrusted object or inhabitant proposal. The host supplies IDs and state.</summary>
public sealed record UnchartedEntityDraft(string Kind, string Name, string Description);

/// <summary>Describes a controlled route and an optional discovery beyond its entrance.</summary>
public sealed record UnchartedSidePassageDraft(string Name, string Gatekeeper, string Destination, string Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedEntityDraft? Discovery = null);

/// <summary>Proposes a later interpretation of one newly found object by a known resident.</summary>
public sealed record UnchartedClueDraft(string Artifact, string ResidentId, string Interpretation);

/// <summary>An untrusted proposal for one bounded expansion or a local consequence.</summary>
public sealed record UnchartedProposal(
    string Outcome, string Name, string Description, string Access, string ExistingPlaceId,
    IReadOnlyList<UnchartedEntityDraft> Entities, UnchartedNarrativeNote? Note = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedAgendaDraft? Agenda = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedSidePassageDraft? SidePassage = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnchartedClueDraft? Clue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LeadEntityId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ArrivalAnchorId = null);

/// <summary>Requests a new private preview or a revision without modifying campaign state.</summary>
public sealed record UnchartedOriginRequest(Guid RequestId, int ExpectedRevision, string Mode, string Description);

/// <summary>Lists the mechanical choices the engine permits for an origin.</summary>
public sealed record UnchartedOriginRules(IReadOnlyList<string> Items, IReadOnlyList<string> Skills, int Level);

/// <summary>Supplies the approved fictional setting and mechanical limits to the origin model.</summary>
public sealed record UnchartedOriginInput(
    string Mode, string Description, string Campaign, string Voice, UnchartedPersonality Personality,
    UnchartedOriginRules Rules, IReadOnlyList<ContactChoice> Evidence, IReadOnlyList<UnchartedGmFact> Facts,
    IReadOnlyList<string> Timeline, UnchartedOriginDraft? Previous, string Variation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Correction = null);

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
    /// <summary>Scopes the GM-selected generation settings to this campaign operation.</summary>
    IDisposable? UsePlayProfile(string? profile) => null;

    /// <summary>Writes optional private announcer copy for an already recorded occasion.</summary>
    Task<ShowCopy?> WriteShowCopyAsync(ShowCopyInput input, CancellationToken ct) => Task.FromResult<ShowCopy?>(null);

    /// <summary>Enables the optional agenda contract for a campaign deployment.</summary>
    bool AgendasEnabled => false;

    /// <summary>Enables the experimental dialogue path for a deployment.</summary>
    bool GroundedDialogueEnabled => false;

    /// <summary>Uses scene-local proposals for sensory actions and explicit investigations.</summary>
    bool LocalExplorationEnabled => false;

    /// <summary>Allows new places to include an optional, mechanically controlled side passage.</summary>
    bool ConsequentialPassagesEnabled => false;

    /// <summary>Allows newly found clues to support later conversations with known residents.</summary>
    bool ClueFollowUpsEnabled => false;

    /// <summary>Limits new cross-scene clues to known return routes and shows directions for existing clues.</summary>
    bool RouteAwareCluesEnabled => false;

    /// <summary>Offers ordinary actions tied to a room's established discovery when they answer a local probe.</summary>
    bool RoomLeadsEnabled => false;

    /// <summary>Varies which ordinary action can resolve a new encounter selected by the route director.</summary>
    bool EncounterConsequencesEnabled => false;

    /// <summary>Allows a directed optional passage to contain a playable discovery in its destination.</summary>
    bool SidePassageDiscoveriesEnabled => false;

    /// <summary>Varies the public evidence offered for newly discovered places on directed routes.</summary>
    bool ArrivalAnchorsEnabled => false;

    /// <summary>Lists the enabled encounter focuses in their preferred order. An empty palette leaves exploration unchanged.</summary>
    IReadOnlyList<string> EncounterPalette => [];

    /// <summary>Chooses how a resident shares one eligible detail.</summary>
    Task<UnchartedDialogueChoice> SelectDialogueAsync(UnchartedDialogueInput input, CancellationToken ct)
        => throw new NotSupportedException("This model does not support grounded dialogue.");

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

    /// <summary>Reads the actor's RPG character sheet and inventory.</summary>
    Task<UnchartedSheet?> SheetAsync(string campaign, string actor, CancellationToken ct);

    /// <summary>Reads campaign events the current actor may see.</summary>
    Task<IReadOnlyList<UnchartedJournalEntry>> JournalAsync(string campaign, string actor, CancellationToken ct);
}
