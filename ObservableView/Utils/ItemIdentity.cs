namespace ObservableView.Utils
{
    /// <summary>
    /// Matches items by identity: reference equality for reference types, so that an item whose <c>Equals</c>
    /// compares by Id is still told apart from a new instance with the same Id; default equality for value types.
    /// </summary>
    internal static class ItemIdentity<T>
    {
        private static readonly bool IsValueType = typeof(T).IsValueType;

        internal static bool IsReferenceType => !IsValueType;

        internal static bool Same(T x, T y)
        {
            return IsValueType ? EqualityComparer<T>.Default.Equals(x, y) : ReferenceEquals(x, y);
        }

        internal static int IndexOf(IList<T> list, T item, int startIndex)
        {
            for (var i = startIndex; i < list.Count; i++)
            {
                if (Same(list[i], item))
                {
                    return i;
                }
            }

            return -1;
        }

        internal static bool SequenceEqual(IList<T> first, IReadOnlyList<T> second)
        {
            if (first.Count != second.Count)
            {
                return false;
            }

            for (var i = 0; i < first.Count; i++)
            {
                if (!Same(first[i], second[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
