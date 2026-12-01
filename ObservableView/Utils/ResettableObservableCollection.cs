namespace ObservableView.Utils
{
    /// <summary>
    /// An <see cref="ObservableCollection{T}"/> that can be filled with a single
    /// <see cref="NotifyCollectionChangedAction.Reset"/> notification.
    /// </summary>
    internal sealed class ResettableObservableCollection<T> : ObservableCollection<T>
    {
        /// <summary>
        /// Replaces all items and raises one <see cref="NotifyCollectionChangedAction.Reset"/>.
        /// Used to fill an empty collection: list controls (e.g. Android's RecyclerView) keep the first visible row
        /// anchored when rows are inserted above it, so filling an empty list item by item below a visible
        /// header or footer would leave the list scrolled down. A reset shows it from the top.
        /// </summary>
        internal void ResetTo(IReadOnlyList<T> items)
        {
            if (this.Count == 0 && items.Count == 0)
            {
                return;
            }

            this.CheckReentrancy();

            this.Items.Clear();
            foreach (var item in items)
            {
                this.Items.Add(item);
            }

            this.OnPropertyChanged(new PropertyChangedEventArgs(nameof(this.Count)));
            this.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            this.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }
}
