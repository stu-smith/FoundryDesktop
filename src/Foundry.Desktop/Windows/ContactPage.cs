using System.Windows;

namespace WhiteLightRising.Foundry;

/// <summary>The website's contact page, for Contact us on the Help menu.</summary>
public static class ContactPage
{
    public const string Url = AboutWindow.Website + "/contact";

    /// <summary>Opens the page in the browser, or says so if it could not be opened, with the address to go to.</summary>
    public static void Open(Window? owner) => Parts.Open(owner, Url);
}
