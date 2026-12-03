using ObservableView.Utils;

namespace ObservableView.Grouping
{
    /// <summary>
    /// Keeps the groups of an <see cref="ObservableView{T}"/> in step with its view, one view change at a time.
    /// Groups are ordered by their first item in the view (the order <c>GroupBy</c> produces),
    /// and the items in a group keep their view order.
    /// </summary>
    internal sealed class GroupIndex<T>
    {
        private readonly ResettableObservableCollection<Grouping<T>> groups = new ResettableObservableCollection<Grouping<T>>();

        // The group of each view item: itemGroups[i] is the group of view[i].
        private readonly List<Grouping<T>> itemGroups = new List<Grouping<T>>();
        private readonly Dictionary<string, Grouping<T>> groupsByKey = new Dictionary<string, Grouping<T>>(StringComparer.Ordinal);
        private readonly HashSet<Grouping<T>> visitedGroups = new HashSet<Grouping<T>>();
        private Grouping<T>? nullKeyGroup;
        private Func<T, string?>? groupKeyOf;

        internal IEnumerable<Grouping<T>> Groups => this.groups;

        /// <summary>
        /// Groups <paramref name="viewItems"/> from scratch with <paramref name="groupKeyOf"/> (no grouping if <c>null</c>).
        /// Raises a single Reset, or nothing if the groups come out the same as before.
        /// </summary>
        internal void Reset(IReadOnlyList<T> viewItems, Func<T, string?>? groupKeyOf)
        {
            this.groupKeyOf = groupKeyOf;
            var layout = groupKeyOf == null ? GroupLayout.Empty : GroupLayout.Create(viewItems, groupKeyOf);

            if (!this.HasLayout(layout))
            {
                var newGroups = new List<Grouping<T>>(layout.Keys.Count);
                for (var i = 0; i < layout.Keys.Count; i++)
                {
                    newGroups.Add(new Grouping<T>(layout.Keys[i], layout.Members[i]));
                }

                this.groups.ResetTo(newGroups);
                this.groupsByKey.Clear();
                this.nullKeyGroup = null;
                foreach (var group in newGroups)
                {
                    this.Register(group);
                }
            }

            this.itemGroups.Clear();
            foreach (var groupOrdinal in layout.ItemGroupOrdinals)
            {
                this.itemGroups.Add(this.groups[groupOrdinal]);
            }
        }

        /// <summary>
        /// Adds <paramref name="item"/>, which has just been inserted into the view at <paramref name="viewIndex"/>.
        /// </summary>
        internal void Insert(int viewIndex, T item)
        {
            if (this.groupKeyOf == null)
            {
                return;
            }

            var key = this.groupKeyOf(item);
            var group = this.Find(key);
            if (group == null)
            {
                var groupIndex = this.CountGroupsBefore(viewIndex);
                group = new Grouping<T>(key, new[] { item });
                this.itemGroups.Insert(viewIndex, group);
                this.Register(group);
                this.groups.Insert(groupIndex, group);
                return;
            }

            var position = this.CountInGroupBefore(group, viewIndex);
            this.itemGroups.Insert(viewIndex, group);
            group.Insert(position, item);

            if (position == 0)
            {
                this.FixGroupPosition(group);
            }
        }

        /// <summary>
        /// Removes the item that has just been removed from the view at <paramref name="viewIndex"/>.
        /// A group that would become empty is removed as a whole.
        /// </summary>
        internal void RemoveAt(int viewIndex)
        {
            if (this.groupKeyOf == null)
            {
                return;
            }

            var group = this.itemGroups[viewIndex];
            var position = this.CountInGroupBefore(group, viewIndex);
            this.itemGroups.RemoveAt(viewIndex);

            if (group.Count == 1)
            {
                this.Unregister(group);
                this.groups.Remove(group);
                return;
            }

            group.RemoveAt(position);

            if (position == 0)
            {
                this.FixGroupPosition(group);
            }
        }

        /// <summary>
        /// Follows an item that has just been moved in the view from <paramref name="oldViewIndex"/> to <paramref name="newViewIndex"/>.
        /// </summary>
        internal void Move(int oldViewIndex, int newViewIndex)
        {
            if (this.groupKeyOf == null)
            {
                return;
            }

            var group = this.itemGroups[oldViewIndex];
            var oldPosition = this.CountInGroupBefore(group, oldViewIndex);
            this.itemGroups.RemoveAt(oldViewIndex);
            this.itemGroups.Insert(newViewIndex, group);
            var newPosition = this.CountInGroupBefore(group, newViewIndex);

            if (oldPosition != newPosition)
            {
                group.Move(oldPosition, newPosition);
            }

            if (oldPosition == 0 || newPosition == 0)
            {
                this.FixGroupPosition(group);
            }
        }

        /// <summary>
        /// Moves the item at <paramref name="viewIndex"/> to another group if its group key has changed.
        /// </summary>
        internal void Update(int viewIndex, T item)
        {
            if (this.groupKeyOf == null)
            {
                return;
            }

            var key = this.groupKeyOf(item);
            if (string.Equals(this.itemGroups[viewIndex].Key, key, StringComparison.Ordinal))
            {
                return;
            }

            this.RemoveAt(viewIndex);
            this.Insert(viewIndex, item);
        }

        private bool HasLayout(GroupLayout layout)
        {
            if (this.groups.Count != layout.Keys.Count)
            {
                return false;
            }

            for (var i = 0; i < this.groups.Count; i++)
            {
                var group = this.groups[i];
                if (!string.Equals(group.Key, layout.Keys[i], StringComparison.Ordinal) ||
                    !ItemIdentity<T>.SequenceEqual(group, layout.Members[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Moves <paramref name="group"/> to its place after its first item changed: groups are ordered by their first item in the view.
        /// </summary>
        private void FixGroupPosition(Grouping<T> group)
        {
            var firstViewIndex = this.itemGroups.IndexOf(group);
            var targetIndex = this.CountGroupsBefore(firstViewIndex);
            var currentIndex = this.groups.IndexOf(group);

            if (currentIndex != targetIndex)
            {
                this.groups.Move(currentIndex, targetIndex);
            }
        }

        /// <summary>
        /// Counts the distinct groups of the view items before <paramref name="viewIndex"/>.
        /// As groups are ordered by their first item, these are the groups that come before a group starting at <paramref name="viewIndex"/>.
        /// </summary>
        private int CountGroupsBefore(int viewIndex)
        {
            if (viewIndex == this.itemGroups.Count)
            {
                return this.groups.Count;
            }

            for (var i = 0; i < viewIndex; i++)
            {
                this.visitedGroups.Add(this.itemGroups[i]);
            }

            var count = this.visitedGroups.Count;
            this.visitedGroups.Clear();
            return count;
        }

        /// <summary>
        /// Counts the items of <paramref name="group"/> before <paramref name="viewIndex"/>, on whichever side of it is shorter
        /// (<paramref name="group"/> holds as many items as <see cref="itemGroups"/> names it), so that changes near the end
        /// of the view, e.g. a loaded page, cost little.
        /// </summary>
        private int CountInGroupBefore(Grouping<T> group, int viewIndex)
        {
            var count = 0;
            if (viewIndex <= this.itemGroups.Count / 2)
            {
                for (var i = 0; i < viewIndex; i++)
                {
                    if (ReferenceEquals(this.itemGroups[i], group))
                    {
                        count++;
                    }
                }

                return count;
            }

            for (var i = viewIndex; i < this.itemGroups.Count; i++)
            {
                if (ReferenceEquals(this.itemGroups[i], group))
                {
                    count++;
                }
            }

            return group.Count - count;
        }

        private Grouping<T>? Find(string? key)
        {
            if (key == null)
            {
                return this.nullKeyGroup;
            }

            return this.groupsByKey.TryGetValue(key, out var group) ? group : null;
        }

        private void Register(Grouping<T> group)
        {
            if (group.Key == null)
            {
                this.nullKeyGroup = group;
            }
            else
            {
                this.groupsByKey[group.Key] = group;
            }
        }

        private void Unregister(Grouping<T> group)
        {
            if (group.Key == null)
            {
                this.nullKeyGroup = null;
            }
            else
            {
                this.groupsByKey.Remove(group.Key);
            }
        }

        /// <summary>
        /// The groups of a list of view items: their keys and members in first-occurrence order,
        /// and for each view item the ordinal of its group.
        /// </summary>
        private sealed class GroupLayout
        {
            internal static readonly GroupLayout Empty = new GroupLayout(0);

            private GroupLayout(int itemCount)
            {
                this.ItemGroupOrdinals = new List<int>(itemCount);
            }

            internal List<string?> Keys { get; } = new List<string?>();

            internal List<List<T>> Members { get; } = new List<List<T>>();

            internal List<int> ItemGroupOrdinals { get; }

            internal static GroupLayout Create(IReadOnlyList<T> viewItems, Func<T, string?> groupKeyOf)
            {
                var layout = new GroupLayout(viewItems.Count);
                var ordinalsByKey = new Dictionary<string, int>(StringComparer.Ordinal);
                var nullKeyOrdinal = -1;

                foreach (var item in viewItems)
                {
                    var key = groupKeyOf(item);
                    var ordinal = key == null ? nullKeyOrdinal : ordinalsByKey.TryGetValue(key, out var o) ? o : -1;
                    if (ordinal < 0)
                    {
                        ordinal = layout.Keys.Count;
                        layout.Keys.Add(key);
                        layout.Members.Add(new List<T>());

                        if (key == null)
                        {
                            nullKeyOrdinal = ordinal;
                        }
                        else
                        {
                            ordinalsByKey.Add(key, ordinal);
                        }
                    }

                    layout.Members[ordinal].Add(item);
                    layout.ItemGroupOrdinals.Add(ordinal);
                }

                return layout;
            }
        }
    }
}
