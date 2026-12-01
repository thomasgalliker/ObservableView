using System.Collections.Specialized;

namespace ObservableView.Tests.TestHelpers
{
    /// <summary>
    /// Rebuilds an <see cref="ObservableCollection{T}"/> from its <see cref="INotifyCollectionChanged.CollectionChanged"/>
    /// events only, the way a list control does. As long as the events are consistent, <see cref="Items"/> equals the collection.
    /// </summary>
    public sealed class CollectionReplica<T>
    {
        private readonly ObservableCollection<T> collection;

        public CollectionReplica(ObservableCollection<T> collection)
        {
            this.collection = collection;
            this.Items = collection.ToList();
            collection.CollectionChanged += this.OnCollectionChanged;
        }

        public List<T> Items { get; private set; }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    this.Items.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                    break;

                case NotifyCollectionChangedAction.Remove:
                    this.EnsureItemsAt(e.OldStartingIndex, e.OldItems!);
                    this.Items.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                    break;

                case NotifyCollectionChangedAction.Replace:
                    this.EnsureItemsAt(e.OldStartingIndex, e.OldItems!);
                    this.Items[e.NewStartingIndex] = (T)e.NewItems![0]!;
                    break;

                case NotifyCollectionChangedAction.Move:
                    this.EnsureItemsAt(e.OldStartingIndex, e.OldItems!);
                    this.Items.RemoveAt(e.OldStartingIndex);
                    this.Items.Insert(e.NewStartingIndex, (T)e.NewItems![0]!);
                    break;

                default:
                    this.Items = this.collection.ToList();
                    break;
            }
        }

        private void EnsureItemsAt(int index, System.Collections.IList expectedItems)
        {
            for (var i = 0; i < expectedItems.Count; i++)
            {
                if (!ReferenceEquals(this.Items[index + i], expectedItems[i]))
                {
                    throw new XunitException($"CollectionChanged names an item at index {index + i} that is not there.");
                }
            }
        }
    }
}
