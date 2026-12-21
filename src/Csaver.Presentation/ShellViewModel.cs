using System.Windows.Input;

namespace Csaver.Presentation;

public sealed class NavigationItem : ObservableObject
{
    private readonly Localizer localizer;
    private bool isSelected;

    public NavigationItem(Localizer localizer, string titleKey, string glyph, IPageViewModel page)
    {
        this.localizer = localizer;
        TitleKey = titleKey;
        Glyph = glyph;
        Page = page;
        localizer.CultureChanged += (_, _) => OnPropertyChanged(nameof(Title));
    }

    public string TitleKey { get; }
    public string Glyph { get; }
    public IPageViewModel Page { get; }
    public string Title => localizer[TitleKey];
    public bool IsSelected { get => isSelected; internal set => SetProperty(ref isSelected, value); }
    public ICommand? SelectCommand { get; internal set; }
    public override string ToString() => Title;
}

public sealed class ShellViewModel : ObservableObject
{
    private readonly Localizer localizer;
    private NavigationItem? selected;

    public ShellViewModel(Localizer localizer, IReadOnlyList<NavigationItem> items, IReadOnlyList<NavigationItem> footerItems)
    {
        this.localizer = localizer;
        Items = items;
        FooterItems = footerItems;
        foreach (var item in AllItems) item.SelectCommand = new RelayCommand(() => Navigate(item));
        var first = items.Concat(footerItems).FirstOrDefault();
        if (first is not null) Select(first);
        localizer.CultureChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(PageTitle));
        };
    }

    public string Title => localizer["App.Title"];
    public IReadOnlyList<NavigationItem> Items { get; }
    public IReadOnlyList<NavigationItem> FooterItems { get; }
    public NavigationItem? Selected => selected;
    public IPageViewModel? CurrentPage => selected?.Page;
    public string PageTitle => selected?.Title ?? string.Empty;

    private IEnumerable<NavigationItem> AllItems => Items.Concat(FooterItems);

    public bool Navigate(NavigationItem item)
    {
        if (!AllItems.Contains(item)) throw new ArgumentException("The item is not part of this navigation.", nameof(item));
        if (ReferenceEquals(item, selected)) return true;
        if (selected is not null && !selected.Page.ConfirmLeave()) return false;
        Select(item);
        return true;
    }

    // Every page is asked, in order, and the first refusal keeps the window open.
    public bool ConfirmClose() => AllItems.All(x => x.Page.ConfirmClose());

    private void Select(NavigationItem item)
    {
        if (selected is not null) selected.IsSelected = false;
        selected = item;
        item.IsSelected = true;
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(PageTitle));
    }
}
