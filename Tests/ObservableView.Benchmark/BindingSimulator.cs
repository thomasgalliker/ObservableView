using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using ObservableView.Benchmark.TestData;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Stands in for a grouped list bound to <see cref="ObservableView{T}.Groups"/> and a label bound to
    /// <see cref="ObservableView{T}.View"/> (e.g. an empty-state check), and counts what they have to do.
    /// Like a data binding, it re-reads a property whenever PropertyChanged names it. Like a list control,
    /// it goes through all items again when it gets a new collection instance or a Reset, and handles
    /// single Add/Remove/Move/Replace notifications one by one.
    /// </summary>
    public sealed class BindingSimulator
    {
        private readonly ObservableView<Shop> observableView;
        private readonly List<INotifyCollectionChanged> groupSubscriptions = new List<INotifyCollectionChanged>();
        private object? view;
        private object? groups;

        public BindingSimulator(ObservableView<Shop> observableView)
        {
            this.observableView = observableView;
            this.observableView.PropertyChanged += this.OnPropertyChanged;
            this.Reread();
        }

        /// <summary>PropertyChanged events for View, Groups and Source.</summary>
        public int PropertyChangedCount { get; private set; }

        /// <summary>Re-reads that returned another collection instance than before: the list control rebinds completely.</summary>
        public int NewInstanceCount { get; private set; }

        /// <summary>Reset notifications of View, Groups or a group.</summary>
        public int ResetCount { get; private set; }

        /// <summary>Add/Remove/Move/Replace notifications of View, Groups or a group.</summary>
        public int ItemNotificationCount { get; private set; }

        /// <summary>Items (and groups) the list control had to go through again because of new instances or resets.</summary>
        public int ItemsProcessedCount { get; private set; }

        /// <summary>
        /// Re-reads View and Groups, as the bindings do after PropertyChanged (e.g. the delayed one after a search).
        /// </summary>
        public void Reread()
        {
            this.BindView();
            this.BindGroups();
        }

        public void ResetCounters()
        {
            this.PropertyChangedCount = 0;
            this.NewInstanceCount = 0;
            this.ResetCount = 0;
            this.ItemNotificationCount = 0;
            this.ItemsProcessedCount = 0;
        }

        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ObservableView<Shop>.View):
                    this.PropertyChangedCount++;
                    this.BindView();
                    break;
                case nameof(ObservableView<Shop>.Groups):
                    this.PropertyChangedCount++;
                    this.BindGroups();
                    break;
                case nameof(ObservableView<Shop>.Source):
                    this.PropertyChangedCount++;
                    break;
            }
        }

        private void BindView()
        {
            var newView = this.observableView.View;
            if (ReferenceEquals(newView, this.view))
            {
                return;
            }

            this.NewInstanceCount++;
            if (this.view is INotifyCollectionChanged oldView)
            {
                oldView.CollectionChanged -= this.OnViewChanged;
            }

            this.view = newView;
            newView.CollectionChanged += this.OnViewChanged;
            this.ItemsProcessedCount += newView.Count;
        }

        private void BindGroups()
        {
            var newGroups = this.observableView.Groups;
            if (ReferenceEquals(newGroups, this.groups))
            {
                return;
            }

            this.NewInstanceCount++;
            if (this.groups is INotifyCollectionChanged oldGroups)
            {
                oldGroups.CollectionChanged -= this.OnGroupsChanged;
            }

            this.groups = newGroups;
            if (newGroups is INotifyCollectionChanged groupsCollection)
            {
                groupsCollection.CollectionChanged += this.OnGroupsChanged;
            }

            this.ProcessAllGroups();
        }

        private void OnViewChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                this.ResetCount++;
                this.ItemsProcessedCount += ((ICollection)sender!).Count;
            }
            else
            {
                this.ItemNotificationCount++;
            }
        }

        private void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                this.ResetCount++;
                this.ProcessAllGroups();
                return;
            }

            this.ItemNotificationCount++;
            if (e.NewItems != null)
            {
                foreach (INotifyCollectionChanged group in e.NewItems)
                {
                    this.Subscribe(group);
                }
            }
        }

        private void OnGroupChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                this.ResetCount++;
                this.ItemsProcessedCount += ((ICollection)sender!).Count;
            }
            else
            {
                this.ItemNotificationCount++;
            }
        }

        private void ProcessAllGroups()
        {
            foreach (var group in this.groupSubscriptions)
            {
                group.CollectionChanged -= this.OnGroupChanged;
            }

            this.groupSubscriptions.Clear();
            foreach (var group in (IEnumerable)this.groups!)
            {
                this.Subscribe((INotifyCollectionChanged)group);
                this.ItemsProcessedCount += 1 + ((ICollection)group).Count;
            }
        }

        private void Subscribe(INotifyCollectionChanged group)
        {
            group.CollectionChanged += this.OnGroupChanged;
            this.groupSubscriptions.Add(group);
        }
    }
}
