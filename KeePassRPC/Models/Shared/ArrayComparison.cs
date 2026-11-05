using System;

namespace KeePassRPC.Models.Shared
{
    // Helpers for "similar enough" comparisons of model arrays. A null array and an empty array
    // are treated as equal here (unlike the strict Equals methods, which keep them distinct).
    internal static class ArrayComparison
    {
        public static bool SimilarItems<T>(T[] a, T[] b, Func<T, T, bool> itemsSimilar)
        {
            int lengthA = a != null ? a.Length : 0;
            int lengthB = b != null ? b.Length : 0;
            if (lengthA != lengthB)
                return false;

            for (int i = 0; i < lengthA; i++)
            {
                if (!itemsSimilar(a[i], b[i]))
                    return false;
            }
            return true;
        }

        public static bool SimilarStrings(string[] a, string[] b)
        {
            return SimilarItems(a, b, (x, y) => string.Equals(x, y));
        }
    }
}
