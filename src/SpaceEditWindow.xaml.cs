using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Noxium;

public partial class SpaceEditWindow : Window
{
    static readonly string[] Colors = { "#3551D2", "#0B8043", "#007B83", "#B06000", "#C5221F", "#8430CE", "#5F6368" };

    readonly bool _editing;
    readonly HashSet<string> _taken;
    readonly bool _ready;

    public string SpaceName { get; private set; } = "";
    public string SpaceColor { get; private set; } = Colors[0];

    public SpaceEditWindow(string? name, List<string> existingNames) : this(name, existingNames, Colors[0], "New space") { }

    public SpaceEditWindow(string? name, List<string> existingNames, string color, string title)
    {
        _editing = name != null;
        _taken = new HashSet<string>(existingNames ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        InitializeComponent();

        TitleText.Text = title;
        OkBtn.Content = _editing ? "Save changes" : "Create space";
        SpaceColor = Colors.Contains(color) ? color : Colors[0];
        SpaceName = name ?? "";

        BuildSwatches();
        NameBox.Text = SpaceName;
        _ready = true;

        Loaded += (_, _) =>
        {
            Motion.Rise(Card, 10, 0.985, 220);
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    void BuildSwatches()
    {
        SwatchGrid.Children.Clear();
        foreach (var hex in Colors)
        {
            var dot = Palette.Brush(hex);
            var rb = new RadioButton
            {
                GroupName = "NoxiumSpaceColor",
                Tag = hex,
                Width = 38,
                Height = 38,
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                IsChecked = string.Equals(hex, SpaceColor, StringComparison.OrdinalIgnoreCase),
                ToolTip = hex,
            };

            var tpl = new ControlTemplate(typeof(RadioButton));
            var root = new FrameworkElementFactory(typeof(Grid));
            var ring = new FrameworkElementFactory(typeof(Border), "Ring");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(19));
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(Border.BorderBrushProperty, System.Windows.Media.Brushes.Transparent);
            ring.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
            var swatch = new FrameworkElementFactory(typeof(Border), "Swatch");
            swatch.SetValue(Border.WidthProperty, 26.0);
            swatch.SetValue(Border.HeightProperty, 26.0);
            swatch.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            swatch.SetValue(Border.BackgroundProperty, dot);
            swatch.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            swatch.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var check = new FrameworkElementFactory(typeof(Icon), "Check");
            check.SetValue(Noxium.Icon.GlyphProperty, "Check");
            check.SetValue(WidthProperty, 15.0);
            check.SetValue(HeightProperty, 15.0);
            check.SetValue(Noxium.Icon.StrokeProperty, System.Windows.Media.Brushes.White);
            check.SetValue(Noxium.Icon.StrokeThicknessProperty, 2.6);
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

            root.AppendChild(ring);
            root.AppendChild(swatch);
            root.AppendChild(check);
            tpl.VisualTree = root;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeManager.Get("BorderStrong"), "Ring"));
            tpl.Triggers.Add(hover);

            var isChecked = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
            isChecked.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeManager.Get("Text"), "Ring"));
            isChecked.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Check"));
            tpl.Triggers.Add(isChecked);

            rb.Template = tpl;
            rb.Checked += (_, _) =>
            {
                SpaceColor = hex;
                foreach (var other in SwatchGrid.Children.OfType<RadioButton>())
                    other.ToolTip = other.Tag as string == hex ? "Selected" : other.Tag as string;
            };
            SwatchGrid.Children.Add(rb);
        }
    }

    void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is DependencyObject)
        {
            try { DragMove(); } catch { }
        }
    }

    void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TrySubmit();
            e.Handled = true;
        }
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter && Keyboard.FocusedElement != OkBtn && Keyboard.FocusedElement != NameBox)
        {
            TrySubmit();
            e.Handled = true;
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    void Ok_Click(object sender, RoutedEventArgs e) => TrySubmit();

    void TrySubmit()
    {
        var name = (NameBox.Text ?? "").Trim();
        if (name.Length == 0)
        {
            ShowError("Give this space a name.");
            return;
        }
        if (_taken.Contains(name))
        {
            ShowError("You already have a space with that name.");
            return;
        }
        SpaceName = name;
        DialogResult = true;
    }

    void ShowError(string text)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = Visibility.Visible;
        NameBox.Focus();
        NameBox.SelectAll();
    }
}
