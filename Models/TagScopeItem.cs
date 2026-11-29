namespace Wolpope.Models
{
    /// <summary>
    /// Элемент выпадающего списка выбора области тегов (Shared, Monitor 1, Monitor 2, LockScreen).
    /// </summary>
    public class TagScopeItem
    {
        public string DisplayName { get; set; } = "";
        public int TargetIndex { get; set; }

        public TagScopeItem() { }

        public TagScopeItem(string displayName, int targetIndex)
        {
            DisplayName = displayName;
            TargetIndex = targetIndex;
        }

        public override string ToString() => DisplayName;
    }
}
