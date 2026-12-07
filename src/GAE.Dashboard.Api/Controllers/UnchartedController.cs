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

    /// <summary>Shows this character's prizes, audience, sponsor agreements and eligible studio notices.</summary>
    [HttpGet("{campaign}/uncharted/systems")]
    public async Task<IActionResult> Systems(string campaign,CancellationToken ct)
        => Ok(await store.GetShowPlayerAsync(campaign,Actor,ct));

    /// <summary>Reads optional policies for the campaign setup workflow.</summary>
    [HttpGet("{campaign}/uncharted/systems/setup"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Setup(string campaign,CancellationToken ct) => Ok(await store.GetSystemsAsync(campaign,ct));

    /// <summary>Lists valid item identifiers for the campaign's reward tables.</summary>
    [HttpGet("{campaign}/uncharted/systems/catalog"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Catalog(string campaign,CancellationToken ct) => Ok(await store.ShowCatalogAsync(campaign,ct));

    /// <summary>Lists private, model-written captions awaiting a factual review by the GM.</summary>
    [HttpGet("{campaign}/uncharted/systems/editions"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Editions(string campaign,CancellationToken ct) => Ok(await store.AnnouncerDraftsAsync(campaign,ct));

    /// <summary>Keeps the immediate caption or publishes original wording to its owner.</summary>
    [HttpPut("{campaign}/uncharted/systems/editions/{id:guid}/{approve:bool}"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Edition(string campaign,Guid id,bool approve,CancellationToken ct)
    {
        await store.ReviewAnnouncerAsync(campaign,id,approve,Actor,ct);
        return NoContent();
    }

    /// <summary>Applies a reviewed campaign policy against its observed revision.</summary>
    [HttpPut("{campaign}/uncharted/systems/setup"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Setup(string campaign,ShowSettings change,CancellationToken ct)
        => Ok(await store.ConfigureSystemsAsync(campaign,change,ct));

    /// <summary>Summarizes attendance and the current in-world clock for the GM.</summary>
    [HttpGet("{campaign}/uncharted/systems/progression"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Progression(string campaign,CancellationToken ct) => Ok(await store.GetShowProgressAsync(campaign,ct));

    /// <summary>Commits a GM phase, time or handoff decision and stores its receipt.</summary>
    [HttpPost("{campaign}/uncharted/systems/progression"), Authorize(Policy=DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Progression(string campaign,ShowClockCommand change,CancellationToken ct)
        => Ok(await store.ChangeShowClockAsync(campaign,change,ct));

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

    /// <summary>Reads the caller's authoritative character sheet, including owned gear.</summary>
    [HttpGet("{campaign}/uncharted/sheet")]
    public async Task<IActionResult> Sheet(string campaign, CancellationToken ct)
        => Ok(await game.SheetAsync(campaign, Actor, ct));

    /// <summary>Reads committed events from the caller's explored locations.</summary>
    [HttpGet("{campaign}/uncharted/journal")]
    public async Task<IActionResult> Journal(string campaign, CancellationToken ct)
        => Ok(await game.JournalAsync(campaign, Actor, ct));

    /// <summary>Shows approved world configurations and the campaign's current selection to a GM.</summary>
    [HttpGet("{campaign}/uncharted/ruleset")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Ruleset(string campaign, CancellationToken ct)
        => Ok(await store.GetRpgRulesetSelectionAsync(campaign, ct));

    /// <summary>Snapshots the GM's selected world rules before the campaign starts.</summary>
    [HttpPut("{campaign}/uncharted/ruleset/{worldId}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> BindRuleset(string campaign, string worldId, CancellationToken ct)
        => Ok(await store.BindRpgRulesetAsync(campaign, worldId, ct));

    /// <summary>Links the verified Discord user to an existing dashboard campaign member.</summary>
    [HttpPut("{campaign}/uncharted/discord/members/{actor}/{discordId}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> LinkDiscord(string campaign, string actor, ulong discordId, CancellationToken ct)
    {
        await store.LinkDiscordAsync(campaign, actor, discordId, ct);
        return NoContent();
    }

    /// <summary>Sets the campaign's opt-in announcement channel, or disables delivery with zero.</summary>
    [HttpPut("{campaign}/uncharted/discord/channel/{channel}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> SetDiscordChannel(string campaign, ulong channel, CancellationToken ct)
    {
        await store.SetDiscordChannelAsync(campaign, channel, ct);
        return NoContent();
    }

    /// <summary>Shows the private tabletop handoff and outstanding reviews to a dashboard GM.</summary>
    [HttpGet("{campaign}/uncharted/gm/dossier")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Dossier(string campaign, CancellationToken ct)
        => Ok(await store.GetDossierAsync(campaign, ct));

    /// <summary>Records the GM's private directive, campaign pause, checkpoint, and review policy.</summary>
    [HttpPut("{campaign}/uncharted/gm/control")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> GmControl(string campaign, UnchartedGmControl control, CancellationToken ct)
    {
        await store.SaveGmControlAsync(campaign, control, ct);
        return NoContent();
    }

    /// <summary>Pauses or resumes one player's autonomous turns.</summary>
    [HttpPut("{campaign}/uncharted/gm/players/{actor}/{paused:bool}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> GmPlayerPause(string campaign, string actor, bool paused, CancellationToken ct)
    {
        await store.SetGmPlayerPauseAsync(campaign, actor, paused, ct);
        return NoContent();
    }

    /// <summary>Stages a bounded tabletop change for a separate decision.</summary>
    [HttpPost("{campaign}/uncharted/gm/reviews")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> StageReview(string campaign, UnchartedIntervention request, CancellationToken ct)
        => Ok(await store.StageGmInterventionAsync(campaign, Actor, request, ct));

    /// <summary>Accepts or declines a pending intervention against the committed state.</summary>
    [HttpPut("{campaign}/uncharted/gm/reviews/{id:guid}/{approve:bool}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> DecideReview(string campaign, Guid id, bool approve, CancellationToken ct)
        => Ok(await store.DecideGmInterventionAsync(campaign, Actor, id, approve, ct));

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
