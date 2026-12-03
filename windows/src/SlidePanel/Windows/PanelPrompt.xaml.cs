using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace SlidePanel.Windows;

public partial class PanelPrompt : Window
{
    internal PanelPrompt(PanelWindow owner, string title, string description, string label, TextBox input,
        Func<string?> apply, string submit, TextBox? siteName, (string Text, Action OnClick)? secondary = null)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        Resources.MergedDictionaries.Add(owner.AppearanceResources);
        foreach (string key in new[] { "HomeAction", "HomeSubmit" }) Resources[key] = owner.FindResource(key);
        Description.Text = description;
        FieldLabel.Content = label;
        FieldLabel.Target = input;
        AutomationProperties.SetName(input, label);
        InputHost.Content = input;
        if (siteName is not null)
        {
            OptionalField.Visibility = Visibility.Visible;
            NameLabel.Target = siteName;
            AutomationProperties.SetName(siteName, "网站名称（选填）");
            NameHost.Content = siteName;
        }
        if (secondary is { } extra)
        {
            SecondaryAction.Content = extra.Text;
            SecondaryAction.Visibility = Visibility.Visible;
            SecondaryAction.Click += (_, _) => extra.OnClick();
        }
        Confirm.Content = submit;
        Confirm.Click += (_, _) =>
        {
            if (apply() is not { } error) { DialogResult = true; return; }
            ShowError(error);
            input.Focus();
        };
        input.TextChanged += (_, _) => ErrorMessage.Visibility = Visibility.Collapsed;
        Loaded += (_, _) =>
        {
            input.Focus();
            if (!input.IsReadOnly)
                input.SelectAll();
        };
    }

    public void ShowError(string error)
    {
        ErrorMessage.Text = error;
        ErrorMessage.Visibility = Visibility.Visible;
    }
}
