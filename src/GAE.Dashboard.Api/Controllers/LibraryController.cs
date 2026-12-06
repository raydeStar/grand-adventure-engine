using System.Security.Claims;
using GAE.Dashboard.Api.Security;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GAE.Dashboard.Api.Controllers;

/// <summary>Exposes the archive and its operator controls under the existing dashboard identities.</summary>
[ApiController]
[Route("api/first-contact/{campaign}/library")]
[Authorize(Policy = DashboardPolicies.UserAccess)]
[ServiceFilter(typeof(FirstContactGate))]
public sealed class LibraryController(FirstContactStore store) : ControllerBase
{
    private const int UploadLimit = 24 * 1024 * 1024;
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    /// <summary>Queues a private file or a bounded wiki import without compiling during the request.</summary>
    [HttpPost("imports")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    [RequestSizeLimit(UploadLimit + 65_536)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit, ValueLengthLimit = 4096, ValueCountLimit = 16)]
    public async Task<IActionResult> Import(string campaign, [FromForm] LibraryUpload upload, CancellationToken ct)
    {
        if (upload.File?.Length > UploadLimit)
            throw new FirstContactException(413, "Upload at most 24 MiB per document.");
        byte[] bytes = [];
        if (upload.File is { Length: > 0 } file)
        {
            using var contents = new MemoryStream((int)file.Length);
            await file.CopyToAsync(contents, ct);
            bytes = contents.ToArray();
        }
        var request = new LibraryImport(upload.Id, upload.Source, upload.Format, upload.Visibility, upload.ExpectedRevision,
            upload.Url, upload.PageLimit);
        var job = await store.QueueLibraryImportAsync(campaign, request, bytes, ct);
        return Accepted(job);
    }

    /// <summary>Lists durable job progress for campaign operators.</summary>
    [HttpGet("imports")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Jobs(string campaign, CancellationToken ct) => Ok(await store.LibraryJobsAsync(campaign, ct));

    /// <summary>Cancels an outstanding job while keeping its checkpoints for an explicit retry.</summary>
    [HttpPut("imports/{id:guid}/cancel")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Cancel(string campaign, Guid id, CancellationToken ct)
        => Ok(await store.CancelLibraryJobAsync(campaign, id, ct));

    /// <summary>Restarts a failed or cancelled import from its last completed segment.</summary>
    [HttpPut("imports/{id:guid}/retry")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Retry(string campaign, Guid id, CancellationToken ct)
        => Accepted(await store.RetryLibraryJobAsync(campaign, id, ct));

    /// <summary>Browses or searches claims using the authenticated explorer's eligibility.</summary>
    [HttpGet("claims")]
    public async Task<IActionResult> Claims(string campaign, [FromQuery] string? query = null, [FromQuery] string? source = null,
        [FromQuery] int skip = 0, [FromQuery] string mode = "lexical", CancellationToken ct = default)
        => Ok(await store.LibraryEntriesAsync(campaign, Actor, User.IsInRole(DashboardRoles.Admin), query ?? "", source ?? "", skip, mode, ct));

    /// <summary>Records a review for a single claim in the latest source revision.</summary>
    [HttpPut("claims/{id}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Review(string campaign, string id, LibraryReview review, CancellationToken ct)
    {
        await store.ReviewLibraryClaimAsync(campaign, id, Actor, review, ct);
        return NoContent();
    }

    /// <summary>Sets a source's lore and rules precedence and its current spoiler boundary.</summary>
    [HttpPut("sources/{source}/authority")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Authority(string campaign, string source, LibraryAuthority authority, CancellationToken ct)
    {
        await store.SetLibraryAuthorityAsync(campaign, source, authority, ct);
        return NoContent();
    }

    /// <summary>Shows the approved source release point.</summary>
    [HttpGet("timeline")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Timeline(string campaign, CancellationToken ct) => Ok(new { point = await store.LibraryClockAsync(campaign, ct) });

    /// <summary>Advances the sources' release point at the GM's discretion.</summary>
    [HttpPut("timeline")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Advance(string campaign, LibraryTimeline input, CancellationToken ct)
    {
        await store.SetLibraryClockAsync(campaign, input.Point, ct);
        return NoContent();
    }
}

/// <summary>Combines a local upload and server-owned import metadata as multipart form data.</summary>
public sealed record LibraryUpload(Guid Id, string Source, string Format, string Visibility, int ExpectedRevision,
    IFormFile? File, string? Url, int PageLimit = 1);

/// <summary>Identifies a GM-selected source release point.</summary>
public sealed record LibraryTimeline(int Point);
