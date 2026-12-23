using System.Windows;

namespace Core.Launcher;

public enum UnsavedChoice
{
    Stay,
    Discard,
    Save,
}

/// <summary>Settings is left with unsaved changes: Enter saves, Escape and closing the prompt stay on the page.</summary>
public partial class UnsavedChangesPrompt : Window
{
    private UnsavedChoice _choice = UnsavedChoice.Stay;

    internal UnsavedChangesPrompt()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
    }

    public static UnsavedChoice Ask(Window owner)
    {
        var prompt = new UnsavedChangesPrompt { Owner = owner };
        prompt.ShowDialog();
        return prompt._choice;
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => Finish(UnsavedChoice.Discard);

    private void OnSave(object sender, RoutedEventArgs e) => Finish(UnsavedChoice.Save);

    private void Finish(UnsavedChoice choice)
    {
        _choice = choice;
        DialogResult = true;
    }
}
