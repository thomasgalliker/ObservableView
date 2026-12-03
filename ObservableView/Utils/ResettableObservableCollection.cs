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
        /// Used when the view or its groups are recalculated from scratch.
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
