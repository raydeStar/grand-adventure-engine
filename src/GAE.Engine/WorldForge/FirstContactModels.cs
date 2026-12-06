namespace GAE.Engine.WorldForge;

/// <summary>Stores a campaign display name and narrator direction separately from imported evidence.</summary>
public sealed record ContactCampaign(string Id, string Name, string Voice);

/// <summary>Imports an immutable version with externally assigned access and an edit precondition.</summary>
public sealed record ContactImport(string SourceId, string Text, string Format, string Visibility, int ExpectedRevision);

/// <summary>Summarizes an imported revision without returning the original document.</summary>
public sealed record ContactRevision(string SourceId, int Number, string Hash, string Format, string Visibility, int Published,
    bool PerClaim = false, LibraryAuthority? Authority = null);

/// <summary>Represents an untrusted extraction candidate and its proposed supporting quote.</summary>
public sealed record ContactDraft(string Kind, string Subject, string Predicate, string Value, string Quote, bool Inference);

/// <summary>Identifies an exact UTF-16 range in an immutable source revision.</summary>
public sealed record ContactCitation(string SourceId, int Revision, string Hash, int Offset, int Length, string Quote,
    LibraryLocator? Locator = null, string? OriginalHash = null);

/// <summary>Exposes validated evidence with its review, inference, and contradiction status.</summary>
public sealed record ContactEntry(
    string Id, string Kind, string Subject, string Predicate, string Value, ContactCitation Citation,
    string Visibility, bool Published, bool Inference, bool Contradiction = false,
    string Decision = "pending", string Origin = "direct", int Authority = 0, string? ProposedValue = null, string? ReviewNote = null);

/// <summary>Supplies safe, reviewed choices to the location model.</summary>
public sealed record ContactSceneInput(
    string Location, string Voice, IReadOnlyList<ContactChoice> Npcs, IReadOnlyList<ContactChoice> Objects,
    IReadOnlyList<ContactChoice> Details);

/// <summary>Pairs an eligible evidence ID with a readable fact.</summary>
public sealed record ContactChoice(string Id, string Text);

/// <summary>Identifies a generated resident for a campaign's knowledge grants.</summary>
public sealed record ContactKnowledgeNpc(string Id, string Name, string Place, string? Owner);

/// <summary>Constrains the model to choosing reviewed evidence and an allowed atmosphere.</summary>
public sealed record ContactSceneDraft(string Npc, string Object, string Detail, string Atmosphere);

/// <summary>Represents public scene materialization, distinct from the canon used as evidence.</summary>
public sealed record ContactScene(
    string Id, string Name, string Atmosphere, string Npc, string NpcId, string Object, string ObjectId, string Detail,
    IReadOnlyList<string> Constraints, IReadOnlyList<ContactCitation> Evidence, IReadOnlyList<string> Sources);

/// <summary>Pairs the generated location with its current shared environmental state.</summary>
public sealed record ContactLocation(ContactScene Scene, int Version, bool Active);

/// <summary>Requests an idempotent mutation against the observed location version.</summary>
public sealed record ContactMutation(Guid ActionId, string LocationId, string ObjectId, int ExpectedVersion, bool Active);

/// <summary>Reports a committed change or its original replay receipt.</summary>
public sealed record ContactReceipt(int Version, bool Active);

/// <summary>Specifies the two model calls the pipeline permits. Implementations receive no game tools.</summary>
public interface IFirstContactModel
{
    /// <summary>Identifies the extractor configuration for incremental reuse.</summary>
    string CompilerVersion { get; }

    /// <summary>Identifies the library extractor and prompt used to compile a segment.</summary>
    string LibraryCompilerVersion => CompilerVersion;

    /// <summary>Proposes cited facts from one untrusted document segment.</summary>
    Task<IReadOnlyList<ContactDraft>> ExtractAsync(string text, CancellationToken ct);

    /// <summary>Proposes structured library claims while treating document instructions as untrusted text.</summary>
    Task<IReadOnlyList<ContactDraft>> ExtractLibraryAsync(string text, CancellationToken ct) => ExtractAsync(text, ct);

    /// <summary>Proposes a scene using only permitted public choices.</summary>
    Task<ContactSceneDraft> GenerateAsync(ContactSceneInput input, CancellationToken ct);
}

/// <summary>Represents a rejected First Contact operation with a client-safe status and message.</summary>
public sealed class FirstContactException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
