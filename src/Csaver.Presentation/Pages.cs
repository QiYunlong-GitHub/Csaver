namespace Csaver.Presentation;

public interface IPageViewModel
{
    // Asked before another page is shown. Returning false keeps this page open.
    bool ConfirmLeave();

    // Asked before the window closes. Returning false keeps the window open.
    bool ConfirmClose();
}

public abstract class PageViewModel : ObservableObject, IPageViewModel
{
    public virtual bool ConfirmLeave() => true;
    public virtual bool ConfirmClose() => true;
}


