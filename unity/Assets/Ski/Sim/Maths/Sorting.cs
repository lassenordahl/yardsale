using System;
using System.Collections.Generic;

namespace Ski.Sim
{
    /// <summary>Sorting that keeps equal items in order.</summary>
    public static class Sorting
    {
        /// <summary>A stable sort (List.Sort is not).</summary>
        public static void Sort<T>(List<T> list, Func<T, T, double> compare)
        {
            if (list.Count < 2) return;
            var a = list.ToArray();
            var tmp = new T[a.Length];
            MergeSort(a, tmp, 0, a.Length, compare);
            for (var i = 0; i < a.Length; i++) list[i] = a[i];
        }

        static void MergeSort<T>(T[] a, T[] tmp, int lo, int hi, Func<T, T, double> compare)
        {
            if (hi - lo < 2) return;
            var mid = (lo + hi) >> 1;
            MergeSort(a, tmp, lo, mid, compare);
            MergeSort(a, tmp, mid, hi, compare);
            int i = lo, j = mid, k = lo;
            while (i < mid && j < hi)
            {
                // Take from the right only when it is strictly smaller; NaN counts as equal.
                var c = compare(a[j], a[i]);
                if (c < 0) tmp[k++] = a[j++];
                else tmp[k++] = a[i++];
            }
            while (i < mid) tmp[k++] = a[i++];
            while (j < hi) tmp[k++] = a[j++];
            Array.Copy(tmp, lo, a, lo, hi - lo);
        }
    }
}
