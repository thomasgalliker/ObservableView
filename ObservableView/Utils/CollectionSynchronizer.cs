using System.Runtime.CompilerServices;

namespace ObservableView.Utils
{
    /// <summary>
    /// Updates an <see cref="ObservableCollection{T}"/> in place so that it matches a target list, raising
    /// fine-grained Remove/Move/Insert notifications instead of replacing the collection. Bound list controls
    /// (e.g. MAUI CollectionView) keep their scroll position this way.
    /// </summary>
    internal static class CollectionSynchronizer
    {
        /// <summary>
        /// Gets the comparer used to match items: reference equality for reference types, so that a new instance
        /// which merely equals an old one (e.g. a reloaded view model with the same Id) replaces it,
        /// and default equality for value types.
        /// </summary>
        internal static IEqualityComparer<T> GetItemComparer<T>()
        {
            return typeof(T).IsValueType ? EqualityComparer<T>.Default : ReferenceEqualityComparer<T>.Instance;
        }

        /// <summary>
        /// Brings <paramref name="target"/> into the order and content of <paramref name="items"/>.
        /// Items no longer present are removed first, then each position is fixed by moving an existing item
        /// or inserting a new one. Duplicate items are matched occurrence by occurrence.
        /// </summary>
        internal static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> items, IEqualityComparer<T> comparer)
        {
            if (items.Count == 0)
            {
                if (target.Count > 0)
                {
                    target.Clear();
                }

                return;
            }

            RemoveSurplusItems(target, items, comparer);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (i < target.Count && comparer.Equals(target[i], item))
                {
                    continue;
                }

                var existingIndex = IndexOf(target, item, i + 1, comparer);
                if (existingIndex >= 0)
                {
                    target.Move(existingIndex, i);
                }
                else
                {
                    target.Insert(i, item);
                }
            }
        }

        private static void RemoveSurplusItems<T>(ObservableCollection<T> target, IReadOnlyList<T> items, IEqualityComparer<T> comparer)
        {
            var remaining = new OccurrenceCounter<T>(items, comparer);

            for (var i = 0; i < target.Count;)
            {
                if (remaining.TryTake(target[i]))
                {
                    i++;
                }
                else
                {
                    target.RemoveAt(i);
                }
            }
        }

        private static int IndexOf<T>(IList<T> list, T item, int startIndex, IEqualityComparer<T> comparer)
        {
            for (var i = startIndex; i < list.Count; i++)
            {
                if (comparer.Equals(list[i], item))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Counts how often each item occurs; supports <c>null</c> items, which <see cref="Dictionary{TKey,TValue}"/> does not.
        /// </summary>
        private sealed class OccurrenceCounter<T>
        {
            private readonly Dictionary<T, int> counts;
            private int nullCount;

            public OccurrenceCounter(IEnumerable<T> items, IEqualityComparer<T> comparer)
            {
                this.counts = new Dictionary<T, int>(comparer);
                foreach (var item in items)
                {
                    if (item is null)
                    {
                        this.nullCount++;
                    }
                    else
                    {
                        this.counts.TryGetValue(item, out var count);
                        this.counts[item] = count + 1;
                    }
                }
            }

            public bool TryTake(T item)
            {
                if (item is null)
                {
                    if (this.nullCount == 0)
                    {
                        return false;
                    }

                    this.nullCount--;
                    return true;
                }

                if (!this.counts.TryGetValue(item, out var count) || count == 0)
                {
                    return false;
                }

                this.counts[item] = count - 1;
                return true;
            }
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T>
        {
            public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();

            public bool Equals(T? x, T? y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(T obj)
            {
                return RuntimeHelpers.GetHashCode(obj!);
            }
        }
    }
}
