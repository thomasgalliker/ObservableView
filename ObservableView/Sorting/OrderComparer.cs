namespace ObservableView.Sorting
{
    /// <summary>
    /// Compares items by a list of <see cref="OrderSpecification{T}"/>s exactly like the LINQ OrderBy/ThenBy chain
    /// used for a full recalculation: <see cref="Comparer{T}.Default"/> on each key, reversed for descending.
    /// Items that compare as equal keep their order in the source (LINQ's ordering is stable).
    /// </summary>
    internal sealed class OrderComparer<T> : IComparer<T>
    {
        private readonly OrderSpecification<T>[] orderSpecifications;

        internal OrderComparer(IEnumerable<OrderSpecification<T>> orderSpecifications)
        {
            this.orderSpecifications = orderSpecifications.ToArray();
        }

        public int Compare(T? x, T? y)
        {
            foreach (var orderSpecification in this.orderSpecifications)
            {
                var result = Comparer<object?>.Default.Compare(orderSpecification.KeySelector(x!), orderSpecification.KeySelector(y!));
                if (result != 0)
                {
                    // Not -result: negating int.MinValue would keep the sign.
                    return orderSpecification.OrderDirection == OrderDirection.Descending ? (result > 0 ? -1 : 1) : result;
                }
            }

            return 0;
        }
    }
}
