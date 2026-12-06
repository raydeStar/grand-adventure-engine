using GAE.Engine.Data;
using Microsoft.EntityFrameworkCore;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record GroundedReply(long Epoch, string Speaker, string Message);

    private async Task<GroundedReply> PlanGroundedReplyAsync(GaeDbContext db, long epoch, string voice,
        UnchartedPersonality personality, UnchartedScene scene, UnchartedEntity speaker, string topic,
        IReadOnlyList<ContactEntry> evidence, string? fulfilledFixture, CancellationToken ct)
    {
        var available = evidence.Select(DescribeClaim)
            .Concat(scene.Entities.Take(8).Select(entity => entity.Kind == "feature"
                ? $"{entity.Name} is {(entity.Active ? "active" : "inactive")}. {entity.Description}"
                : $"{entity.Name} is here. {entity.Description}"))
            .Concat((scene.Agendas ?? []).Where(agenda => agenda.Npc == speaker.Name && agenda.Stage != "resolved")
                .Select(agenda => $"\"I'd like you to activate {agenda.Fixture}.\""));
        if (fulfilledFixture is not null)
            available = available.Prepend($"\"Thank you for activating {fulfilledFixture} for me.\"");
        var details = available.Distinct(StringComparer.Ordinal)
            .Select((detail, index) => new ContactChoice($"detail-{index + 1}", detail))
            .ToArray();

        await db.Database.CloseConnectionAsync();
        var choice = await uncharted.SelectDialogueAsync(
            new UnchartedDialogueInput(speaker.Name, voice, personality, topic, details), ct);
        var delivery = choice?.Delivery switch
        {
            "plain" => $"{speaker.Name} speaks plainly.",
            "dry" => $"{speaker.Name} gives you a dry look.",
            "quiet" => $"{speaker.Name} lowers their voice.",
            "wary" => $"{speaker.Name} weighs their words.",
            _ => throw new FirstContactException(502, "The resident's reply did not use an available delivery.")
        };
        var answer = choice!.Detail == ""
            ? $"{speaker.Name} has no answer to your question."
            : details.FirstOrDefault(detail => detail.Id == choice.Detail)?.Text
                ?? throw new FirstContactException(502, "The resident's reply did not use an available detail.");
        await db.Database.OpenConnectionAsync(ct);
        return new GroundedReply(epoch, speaker.Id, $"{delivery} {answer}");
    }

    private static string DescribeClaim(ContactEntry entry)
    {
        var value = entry.Value.Trim().TrimEnd('.', '!', '?');
        return entry.Kind switch
        {
            "constraint" when value.Length > 0 => $"{entry.Subject}. {char.ToUpperInvariant(value[0])}{value[1..]}.",
            "alias" => $"{entry.Subject} also goes by {value}.",
            _ => $"{entry.Subject} has {entry.Predicate.Replace('_', ' ')} recorded as {value}."
        };
    }
}
