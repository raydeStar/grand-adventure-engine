using System.Security.Claims;
using GAE.Dashboard.Api.Security;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GAE.Dashboard.Api.Controllers;

/// <summary>Provides an opt-in natural-language campaign route to existing dashboard accounts.</summary>
[ApiController]
[Route("api/first-contact")]
[Authorize(Policy = DashboardPolicies.UserAccess)]
[ServiceFilter(typeof(FirstContactGate))]
public sealed class UnchartedController(IUnchartedGameMaster game, FirstContactStore store) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    /// <summary>Allows the existing dashboard to show the experimental exploration workspace.</summary>
    [HttpGet("uncharted/status")]
    public IActionResult Status() => NoContent();

    /// <summary>Looks at the current scene and observed passages without changing the world.</summary>
    [HttpGet("{campaign}/uncharted/scene")]
    public async Task<IActionResult> Scene(string campaign, CancellationToken ct)
        => Ok(await game.InspectAsync(campaign, Actor, ct));

    /// <summary>Submits a scoped natural-language turn with an idempotent receipt.</summary>
    [HttpPost("{campaign}/uncharted/turns")]
    public async Task<IActionResult> Turn(string campaign, UnchartedTurn turn, CancellationToken ct)
        => Ok(await game.PlayAsync(campaign, Actor, turn, ct));

    /// <summary>Searches published facts the authenticated player is allowed to read.</summary>
    [HttpGet("{campaign}/uncharted/knowledge")]
    public async Task<IActionResult> Knowledge(string campaign, [FromQuery] string query, CancellationToken ct)
        => Ok(await game.SearchKnowledgeAsync(campaign, Actor, query, ct));

    /// <summary>Reads the caller's private preview or accepted origin.</summary>
    [HttpGet("{campaign}/uncharted/origin")]
    public async Task<IActionResult> Origin(string campaign, CancellationToken ct)
        => Ok(await store.GetOriginAsync(campaign, Actor, ct));

    /// <summary>Rerolls or revises an origin before gameplay is committed.</summary>
    [HttpPost("{campaign}/uncharted/origin/preview")]
    public async Task<IActionResult> PreviewOrigin(string campaign, UnchartedOriginRequest request, CancellationToken ct)
        => Ok(await store.PreviewOriginAsync(campaign, Actor, request, ct));

    /// <summary>Commits the selected preview and its private starting scene.</summary>
    [HttpPut("{campaign}/uncharted/origin/{revision:int}/accept")]
    public async Task<IActionResult> AcceptOrigin(string campaign, int revision, CancellationToken ct)
        => Ok(await store.AcceptOriginAsync(campaign, Actor, revision, ct));

    /// <summary>Returns the campaign's generation personality to a dashboard GM.</summary>
    [HttpGet("{campaign}/uncharted/personality")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Personality(string campaign, CancellationToken ct)
        => Ok(await store.GetPersonalityAsync(campaign, ct));

    /// <summary>Edits the campaign's future generation profile.</summary>
    [HttpPut("{campaign}/uncharted/personality")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> SavePersonality(string campaign, UnchartedPersonality profile, CancellationToken ct)
    {
        await store.SavePersonalityAsync(campaign, profile, ct);
        return NoContent();
    }

    /// <summary>Records a human-authored world fact independently of imported canon.</summary>
    [HttpPut("{campaign}/uncharted/facts")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> SaveFact(string campaign, UnchartedGmFact fact, CancellationToken ct)
    {
        await store.SaveUnchartedFactAsync(campaign, fact, ct);
        return NoContent();
    }
}
