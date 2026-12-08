using System.Text.Json;

namespace FoxOffice.Core;

public sealed class Slide { public string Title { get; set; } = "新幻灯片"; public string Body { get; set; } = ""; }
public sealed class PresentationDeck
{
    public int Version { get; set; } = 1;
    public List<Slide> Slides { get; set; } = [new Slide()];
    public string Serialize() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
    public static PresentationDeck Load(string json)
    {
        var deck = JsonSerializer.Deserialize<PresentationDeck>(json) ?? throw new FormatException("Empty presentation.");
        if (deck.Version != 1 || deck.Slides.Count is < 1 or > 2000) throw new FormatException("Unsupported presentation deck.");
        if (deck.Slides.Any(s => s.Title.Length > 10000 || s.Body.Length > 1_000_000)) throw new FormatException("Presentation text exceeds safety limit.");
        return deck;
    }
}
