using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace ObservableView.Benchmark.TestData
{
    /// <summary>
    /// An <see cref="ObservableCollection{T}"/> that adds and removes a page of items with a single notification,
    /// like Paging.MAUI's InfiniteScrollCollection does when it loads the next page.
    /// </summary>
    public sealed class PagedCollection<T> : ObservableCollection<T>
    {
        public PagedCollection(IEnumerable<T> items)
            : base(items)
        {
        }

        public void AddRange(IReadOnlyList<T> items)
        {
            this.CheckReentrancy();

            var startIndex = this.Count;
            foreach (var item in items)
            {
                this.Items.Add(item);
            }

            this.RaiseChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items.ToList(), startIndex));
        }

        public void RemoveRange(int startIndex, int count)
        {
            this.CheckReentrancy();

            var removedItems = this.Items.Skip(startIndex).Take(count).ToList();
            for (var i = 0; i < count; i++)
            {
                this.Items.RemoveAt(startIndex);
            }

            this.RaiseChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removedItems, startIndex));
        }

        private void RaiseChanged(NotifyCollectionChangedEventArgs e)
        {
            this.OnPropertyChanged(new PropertyChangedEventArgs(nameof(this.Count)));
            this.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            this.OnCollectionChanged(e);
        }
    }
}
