using GAE.Engine.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record DialogueDetail(string Text, ContactEntry? Claim = null, string? Action = null);
    private sealed record GroundedReply(long Epoch, string Speaker, string Message, DialogueDetail? Detail);

    private async Task<GroundedReply> PlanGroundedReplyAsync(GaeDbContext db, long epoch, string voice,
        UnchartedPersonality personality, UnchartedScene scene, UnchartedEntity speaker, string topic,
        IReadOnlyList<ContactEntry> evidence, string? fulfilledFixture, bool opening, CancellationToken ct)
    {
        var available = evidence.Select(claim => new DialogueDetail(DescribeClaim(claim), claim))
            .Concat(scene.Entities.Where(entity => entity.Id != speaker.Id).Take(8).Select(entity =>
                new DialogueDetail(entity.Kind == "feature"
                    ? $"{entity.Name} is {(entity.Active ? "active" : "inactive")}. {entity.Description}"
                    : entity.Description, Action: $"inspect {entity.Name}")))
            .Concat((scene.Agendas ?? []).Where(agenda => agenda.Npc == speaker.Name && agenda.Stage != "resolved")
                .Select(agenda => new DialogueDetail($"I'd like you to activate {agenda.Fixture}.", Action: $"activate {agenda.Fixture}")));
        if (fulfilledFixture is not null)
            available = available.Prepend(new DialogueDetail($"Thank you for activating {fulfilledFixture} for me."));
        var details = available.DistinctBy(detail => detail.Text, StringComparer.Ordinal)
            .Select((detail, index) => (Id: $"detail-{index + 1}", Detail: detail))
            .ToDictionary(item => item.Id, item => item.Detail);

        await db.Database.CloseConnectionAsync();
        var choices = details.Select(pair => new ContactChoice(pair.Key, pair.Value.Text)).ToArray();
        var spoken = ResidentAside().Match(speaker.Description);
        var aside = spoken.Success ? spoken.Groups[1].Value.Trim() : null;
        var choice = await uncharted.SelectDialogueAsync(
            new UnchartedDialogueInput(speaker.Name, voice, personality, topic, choices, speaker.Description, aside), ct);
        DialogueDetail? selected = null;
        if (choice?.Detail is null || choice.Detail != "" && !details.TryGetValue(choice.Detail, out selected))
            throw new FirstContactException(502, "The resident's reply did not use an available detail.");
        var line = selected?.Text ?? (opening ? aside ?? "Go on. I'm listening." : "I don't know.");
        var message = choice.Delivery switch
        {
            "plain" => $"{speaker.Name} says, “{line}”",
            "dry" => $"“{line}” {speaker.Name} doesn't blink.",
            "quiet" => $"{speaker.Name} leans close. “{line}”",
            "wary" => $"{speaker.Name} measures each word. “{line}”",
            "off-record" => $"“Between us,” {speaker.Name} murmurs. “{line}”",
            "brisk" => $"{speaker.Name} gets straight to it. “{line}”",
            "delighted" => $"{speaker.Name} breaks into a grin. “{line}”",
            "personal" when aside is not null => selected is null
                ? $"{speaker.Name} says, “{line}”" : $"“{line}” {speaker.Name} adds, “{aside}”",
            _ => throw new FirstContactException(502, "The resident's reply did not use an available delivery.")
        };
        await db.Database.OpenConnectionAsync(ct);
        return new GroundedReply(epoch, speaker.Id, message, selected);
    }

    [GeneratedRegex("[“\u0022]([^“”\u0022\\r\\n]{2,120})[”\u0022]")]
    private static partial Regex ResidentAside();

    // Read the selected claim aloud. A citation may also contain other claims, including unreviewed ones.
    private static string DescribeClaim(ContactEntry entry)
    {
        var subject = entry.Subject.Trim();
        var predicate = entry.Predicate.Replace('_', ' ').Trim();
        var value = entry.Value.Trim().TrimEnd('.', '!', '?');
        if (entry.Kind == "constraint" && predicate == "rule")
            return SpokenSentence(value);
        if (entry.Kind == "alias")
            return $"{subject} also goes by {value}.";
        if (entry.Kind == "relationship" && predicate == "at")
            return $"{subject} is at {value}.";

        // Recover natural syntax only when it matches the approved fields. Never perform a wholesale quote readout.
        if (entry.Decision != "corrected" && ReviewedClause(entry, value) is { } clause)
            return SpokenSentence(clause);
        return entry.Kind switch
        {
            "constraint" or "culture" or "event" when predicate is "rule" or "custom" or "event"
                => SpokenSentence(value),
            "entity" when predicate == "type" => $"{subject} is {(StartsWithVowel(value) ? "an" : "a")} {value}.",
            "relationship" => SpokenSentence($"{subject} {predicate} {value}"),
            _ => SpokenSentence($"The {predicate} of {subject} is {value}")
        };
    }

    private static readonly HashSet<string> GrammaticalWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "of", "to", "as", "at", "for", "on", "in", "by", "with", "from",
        "is", "was", "were", "are", "be", "been", "being", "has", "have", "had", "its",
        "do", "does", "did", "that", "only", "occasionally", "sometimes", "now"
    };

    private static string? ReviewedClause(ContactEntry entry, string value)
    {
        var vocabulary = WorldKey($"{entry.Subject} {entry.Predicate} {value}").Split(' ').ToHashSet(StringComparer.Ordinal);
        var subjectKey = " " + WorldKey(entry.Subject) + " ";
        var valueKey = " " + WorldKey(value) + " ";
        foreach (var sentence in entry.Citation.Quote.Split(['.', '!', '?', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var clause = sentence;
            const string timeline = "On the current timeline ";
            if (clause.StartsWith(timeline, StringComparison.OrdinalIgnoreCase))
                clause = clause[timeline.Length..];
            var attribution = clause.IndexOf(" record that ", StringComparison.OrdinalIgnoreCase);
            if (attribution > 0 && clause.StartsWith("Notes on ", StringComparison.OrdinalIgnoreCase))
                clause = clause[(attribution + " record that ".Length)..];
            if (Matches(clause)) return clause;
            // These boundaries let one approved assertion stand alone without repeating adjacent source material.
            var relative = clause.IndexOf(", which ", StringComparison.OrdinalIgnoreCase);
            if (relative > 0 && Matches(clause[..relative])) return clause[..relative];
            var concession = clause.IndexOf(", although ", StringComparison.OrdinalIgnoreCase);
            if (concession > 0 && Matches(clause[..concession])) return clause[..concession];
            var reported = clause.IndexOf(" discovered that ", StringComparison.OrdinalIgnoreCase);
            if (reported > 0 && Matches(clause[(reported + " discovered that ".Length)..]))
                return clause[(reported + " discovered that ".Length)..];
        }
        return null;

        bool Matches(string candidate)
        {
            var words = WorldKey(candidate);
            var key = " " + words + " ";
            return key.Contains(valueKey, StringComparison.Ordinal) &&
                (key.Contains(subjectKey, StringComparison.Ordinal) || key == valueKey) &&
                words.Split(' ').All(word => vocabulary.Contains(word) || GrammaticalWords.Contains(word));
        }
    }

    private static bool StartsWithVowel(string text) => text.Length > 0 && "aeiouAEIOU".Contains(text[0]);

    private static string SpokenSentence(string text) =>
        text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..].TrimEnd('.', '!', '?') + ".";
}
