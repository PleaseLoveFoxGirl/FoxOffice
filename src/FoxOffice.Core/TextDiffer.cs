namespace FoxOffice.Core;

public enum DiffKind { Same, Added, Removed }
public sealed record DiffLine(DiffKind Kind, string Text);
public static class TextDiffer
{
    public static List<DiffLine> Compare(string left, string right)
    {
        string[] a = left.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'), b = right.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if ((long)a.Length * b.Length > 4_000_000) throw new NotSupportedException("Files are too large for line comparison; split them into smaller sections.");
        var lengths = new int[a.Length + 1, b.Length + 1]; for (int i = a.Length - 1; i >= 0; i--) for (int j = b.Length - 1; j >= 0; j--) lengths[i, j] = a[i] == b[j] ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
        var result = new List<DiffLine>(a.Length + b.Length); int x = 0, y = 0; while (x < a.Length && y < b.Length) { if (a[x] == b[y]) { result.Add(new(DiffKind.Same, a[x++])); y++; } else if (lengths[x + 1, y] >= lengths[x, y + 1]) result.Add(new(DiffKind.Removed, a[x++])); else result.Add(new(DiffKind.Added, b[y++])); } while (x < a.Length) result.Add(new(DiffKind.Removed, a[x++])); while (y < b.Length) result.Add(new(DiffKind.Added, b[y++])); return result;
    }
}
