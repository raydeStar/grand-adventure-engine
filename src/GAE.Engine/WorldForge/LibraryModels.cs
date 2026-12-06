namespace GAE.Engine.WorldForge;

/// <summary>Locates a cited quote within the imported artifact as well as its immutable extracted text.</summary>
public sealed record LibraryLocator(int? Page = null, string? Chapter = null, string? Section = null, string? Url = null,
    string? ArchiveEntry = null);

/// <summary>Identifies a durable import and the intended source revision without publishing it.</summary>
public sealed record LibraryImport(Guid Id, string Source, string Format, string Visibility, int ExpectedRevision,
    string? Url = null, int PageLimit = 1);

/// <summary>Reports retryable import status and counters without exposing archive contents.</summary>
public sealed record LibraryJob(Guid Id, string Source, string Format, string Status, int Completed, int Total,
    int Reused, string? Message, int? Revision, DateTimeOffset UpdatedAt);

/// <summary>Assigns independent editorial precedence and a release point to a library source.</summary>
public sealed record LibraryAuthority(int Setting, int Mechanics, int UnlockAt);

/// <summary>Changes the disposition of a single cited claim without modifying its source.</summary>
public sealed record LibraryReview(string Decision, string? Value = null, string? Note = null);

internal sealed record LibraryPart(string Text, LibraryLocator? Locator);
internal sealed record LibraryDocument(IReadOnlyList<LibraryPart> Parts, string? Warning = null);

/// <summary>Reads text from public wiki pages subject to the deployment's remote import policy.</summary>
public interface ILibraryWikiReader
{
    /// <summary>Returns bounded public wiki page contents for an authorized and validated remote import.</summary>
    Task<IReadOnlyList<LibraryWikiPage>> ReadAsync(string url, int pageLimit, CancellationToken ct);
}

/// <summary>Carries one fetched HTML document and its canonical request URL into the offline parser.</summary>
public sealed record LibraryWikiPage(string Url, string Html);
