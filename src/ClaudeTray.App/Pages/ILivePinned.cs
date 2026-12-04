namespace ClaudeTray.App.Pages;

/// <summary>A pinned part that moves, and must stop while nobody can see it.</summary>
internal interface ILivePinned
{
    /// <summary>True while the part is on screen.</summary>
    bool Playing { set; }
}
