using ObservableView.Grouping;

namespace MauiSampleApp.Grouping
{
    /// <summary>
    /// Uses the level text itself (e.g. "Level 1") as group key.
    /// </summary>
    public class LevelGroupKeyAlgorithm : GroupKeyAlgorithm<string>
    {
        public override string? GetGroupKey(string? level)
        {
            return level;
        }
    }
}
