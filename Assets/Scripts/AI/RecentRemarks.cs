using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DesktopBoni.AI
{
    public sealed class RecentRemarks
    {
        private readonly Queue<string> recent = new Queue<string>();
        public void Clear() => recent.Clear();

        public bool Accept(string line)
        {
            var normalized = new StringBuilder();
            foreach (char c in line.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (char.IsLetterOrDigit(c)) { normalized.Append(c); }
                else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
                    normalized.Length > 0 && normalized[normalized.Length - 1] != ' ') { normalized.Append(' '); }
            }
            string value = normalized.ToString().TrimEnd();
            if (value.Length == 0 || value == "silencio") { return false; }
            foreach (string previous in recent)
            {
                if (Similar(value, previous)) { return false; }
            }
            if (recent.Count == 6) { recent.Dequeue(); }
            recent.Enqueue(value);
            return true;
        }

        private static bool Similar(string a, string b)
        {
            if (a == b) { return true; }
            var words = new HashSet<string>(a.Split(' '));
            var other = new HashSet<string>(b.Split(' '));
            int total = words.Count + other.Count;
            words.IntersectWith(other);
            if (words.Count * 10 >= total * 4) { return true; }
            int tolerance = Math.Max(a.Length, b.Length) / 5;
            if (Math.Abs(a.Length - b.Length) > tolerance) { return false; }
            var distances = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) { distances[j] = j; }
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = distances[0];
                distances[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int above = distances[j];
                    distances[j] = Math.Min(Math.Min(above, distances[j - 1]) + 1,
                        diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = above;
                }
            }
            return distances[b.Length] <= tolerance;
        }
    }
}
