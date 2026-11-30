using System.Security.Cryptography;
using System.Text;

namespace Nexode.Core.Security;

public sealed record PasswordOptions
{
    public int Length { get; init; } = 20;
    public bool Upper { get; init; } = true;
    public bool Lower { get; init; } = true;
    public bool Digits { get; init; } = true;
    public bool Symbols { get; init; } = true;
    /// <summary>Leaves out characters that are easy to confuse (0 O o 1 l I |).</summary>
    public bool NoAmbiguous { get; init; } = true;
    /// <summary>Words instead of characters; <see cref="Length"/> is then the word count.</summary>
    public bool Passphrase { get; init; }
}

/// <summary>Random passwords and passphrases from the system CSPRNG (uniform, no modulo bias).</summary>
public static class PasswordGenerator
{
    private const string UpperChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string LowerChars = "abcdefghijklmnopqrstuvwxyz";
    private const string DigitChars = "0123456789";
    private const string SymbolChars = "!#$%&*+-=?@^_~.:,;";
    private const string Ambiguous = "0Oo1lI|";

    // Short, distinct English words (EFF-style); 256 words = 8 bits each.
    private static readonly string[] Words =
    [
        "acid", "acorn", "actor", "agent", "album", "alley", "amber", "anchor", "angle", "apple", "april", "arena", "arrow", "atlas", "audio", "autumn",
        "badge", "bagel", "baker", "bamboo", "banjo", "basil", "beach", "bench", "berry", "bison", "blade", "blaze", "bloom", "board", "bonus", "brave",
        "bread", "brick", "bride", "brook", "brush", "cabin", "cable", "cactus", "camel", "candy", "canoe", "cargo", "cedar", "chalk", "charm", "chess",
        "chili", "cider", "cinema", "civic", "clerk", "cliff", "cloud", "clover", "coach", "cobra", "cocoa", "comet", "coral", "cotton", "crane", "crisp",
        "crown", "cubic", "curry", "daisy", "dance", "delta", "denim", "depot", "diary", "dingo", "disco", "dodge", "dolphin", "donut", "dove", "dragon",
        "drift", "drum", "eagle", "earth", "easel", "echo", "elbow", "elder", "ember", "enjoy", "epoch", "equal", "fable", "falcon", "fancy", "feast",
        "fence", "ferry", "fiber", "field", "flame", "flint", "flora", "flute", "focus", "forest", "fossil", "frost", "fudge", "galaxy", "garden", "gecko",
        "giant", "ginger", "glade", "globe", "glove", "goose", "grain", "grape", "gravy", "guide", "guitar", "habit", "harbor", "hazel", "heron", "honey",
        "hotel", "humor", "igloo", "image", "index", "indigo", "inlet", "iris", "island", "ivory", "jacket", "jaguar", "jelly", "jewel", "jolly", "judge",
        "juice", "kayak", "kettle", "kiwi", "koala", "label", "ladder", "lagoon", "lemon", "level", "lilac", "linen", "lobby", "lotus", "lunar", "magic",
        "mango", "maple", "marble", "meadow", "medal", "melon", "metro", "mint", "mocha", "model", "monk", "moose", "motor", "music", "nectar", "noble",
        "north", "novel", "oasis", "ocean", "olive", "omega", "onion", "opera", "orbit", "otter", "oyster", "paddle", "panda", "paper", "parade", "pearl",
        "pepper", "piano", "pilot", "pixel", "planet", "plaza", "polar", "pony", "prism", "pulse", "quartz", "quest", "quiet", "quilt", "radar", "radio",
        "raven", "relay", "rhino", "ribbon", "river", "robin", "rocket", "rodeo", "royal", "ruby", "saddle", "salad", "salmon", "satin", "scout", "shadow",
        "sierra", "silver", "sketch", "slate", "solar", "sonic", "spark", "spice", "spruce", "squid", "stone", "storm", "sugar", "summit", "swift", "tango",
        "temple", "thunder", "tiger", "timber", "toast", "topaz", "torch", "tulip", "tundra", "umbra", "union", "urban", "valley", "velvet", "violet", "walnut"
    ];

    public static string Generate(PasswordOptions o)
    {
        if (o.Passphrase)
        {
            var count = Math.Clamp(o.Length, 3, 12);
            var words = Enumerable.Range(0, count).Select(_ => Words[RandomNumberGenerator.GetInt32(Words.Length)]).ToList();
            if (o.Upper) words = words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]).ToList();
            var phrase = string.Join(o.Symbols ? "-" : " ", words);
            return o.Digits ? phrase + (o.Symbols ? "-" : " ") + RandomNumberGenerator.GetInt32(10, 100) : phrase;
        }

        var sets = new List<string>();
        if (o.Upper) sets.Add(UpperChars);
        if (o.Lower) sets.Add(LowerChars);
        if (o.Digits) sets.Add(DigitChars);
        if (o.Symbols) sets.Add(SymbolChars);
        if (sets.Count == 0) sets.Add(LowerChars);
        if (o.NoAmbiguous) sets = sets.Select(s => new string(s.Where(c => !Ambiguous.Contains(c)).ToArray())).ToList();

        var length = Math.Clamp(o.Length, Math.Max(4, sets.Count), 128);
        var all = string.Concat(sets);
        var chars = new char[length];
        // One character from every chosen set, the rest from all, then shuffled.
        for (var i = 0; i < length; i++)
        {
            var pool = i < sets.Count ? sets[i] : all;
            chars[i] = pool[RandomNumberGenerator.GetInt32(pool.Length)];
        }

        for (var i = length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    /// <summary>Entropy in bits for the options (shown as a strength meter).</summary>
    public static double Entropy(PasswordOptions o)
    {
        if (o.Passphrase) return Math.Clamp(o.Length, 3, 12) * Math.Log2(Words.Length) + (o.Digits ? Math.Log2(90) : 0);
        var pool = new StringBuilder();
        if (o.Upper) pool.Append(UpperChars);
        if (o.Lower) pool.Append(LowerChars);
        if (o.Digits) pool.Append(DigitChars);
        if (o.Symbols) pool.Append(SymbolChars);
        var size = pool.ToString().Count(c => !o.NoAmbiguous || !Ambiguous.Contains(c));
        return size == 0 ? 0 : Math.Clamp(o.Length, 4, 128) * Math.Log2(size);
    }
}
