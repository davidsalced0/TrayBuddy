using System.Collections.ObjectModel;
using ClaudeTray.Core.Presentation;

namespace ClaudeTray.App.ViewModels;

/// <summary>A section of the session window ("NEEDS YOU", "WORKING", …).</summary>
internal sealed class SessionGroupViewModel
{
    public SessionGroupViewModel(StatusGroup group)
    {
        Group = group;
        Title = SessionPresentation.Title(group);
    }

    public StatusGroup Group { get; }

    public string Title { get; }

    public ObservableCollection<SessionItemViewModel> Items { get; } = [];
}
