using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public sealed record EntryRow(CalendarEntry Entry)
{
    public string When => Entry.Time?.ToString("HH:mm", Texts.Culture) ?? Texts.Get("Calendar_AllDay");
    public string Details => string.Join("\n", new[] { Entry.Place, Entry.Note }.Where(s => s != ""));
    public Visibility DetailsVisibility => Details == "" ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Einfacher Monatskalender ohne Erinnerungen. Sichtbar nur, wenn er in den Einstellungen eingeschaltet ist.</summary>
public partial class CalendarView : UserControl
{
    private readonly MainWindow _shell;
    private DateOnly _day = DateOnly.FromDateTime(DateTime.Today);
    private CalendarEntry _editing = new();

    public CalendarView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        var names = Texts.Culture.DateTimeFormat.AbbreviatedDayNames;
        foreach (var name in names.Skip(1).Append(names[0]))
            WeekDays.Children.Add(new TextBlock { Text = name, FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        TimeBox.Items.Add(Texts.Get("Calendar_AllDay"));
        for (var t = 6 * 60; t < 24 * 60; t += 30)
            TimeBox.Items.Add($"{t / 60:00}:{t % 60:00}");
        Refresh();
    }

    private void Refresh()
    {
        var first = new DateOnly(_day.Year, _day.Month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var weeks = (first.AddMonths(1).DayNumber - start.DayNumber + 6) / 7;
        var entries = _shell.State.Store.GetEntries(start, start.AddDays(weeks * 7 - 1)).ToLookup(e => e.Day);
        MonthText.Text = Texts.Date(_day, "MMMM yyyy");
        Days.Rows = weeks;
        Days.Children.Clear();
        for (var i = 0; i < weeks * 7; i++)
            Days.Children.Add(DayButton(start.AddDays(i), [.. entries[start.AddDays(i)]]));

        DayText.Text = Texts.Date(_day, "dddd, d. MMMM");
        Entries.ItemsSource = entries[_day].Select(e => new EntryRow(e)).ToList();
        NoEntries.Show(!entries[_day].Any());
        DayPanel.Show(true);
        Editor.Show(false);
    }

    private Button DayButton(DateOnly day, IReadOnlyList<CalendarEntry> entries)
    {
        var today = day == DateOnly.FromDateTime(DateTime.Today);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        panel.Children.Add(new TextBlock
        {
            Text = day.Day.ToString(),
            FontSize = 21,
            FontWeight = today ? FontWeights.Bold : FontWeights.Normal,
            Foreground = (Brush)FindResource(today ? "Blue" : day.Month == _day.Month ? "Ink" : "Disabled"),
        });
        foreach (var e in entries.Take(entries.Count > 2 ? 1 : 2))
            panel.Children.Add(Line(e.Title));
        if (entries.Count > 2)
            panel.Children.Add(Line($"+ {entries.Count - 1}"));
        var button = new Button
        {
            Style = (Style)FindResource("CalendarDay"),
            Content = panel,
            Background = (Brush)FindResource(day == _day ? "BlueTint" : "Surface"),
            BorderBrush = (Brush)FindResource(day == _day ? "Blue" : "Border"),
        };
        AutomationProperties.SetName(button, string.Join(", ", entries.Select(e => e.Title).Prepend(Texts.Date(day, "d. MMMM"))));
        button.Click += (_, _) => { _day = day; Refresh(); };
        return button;

        TextBlock Line(string text) => new() { Text = text, FontSize = 15, Foreground = (Brush)FindResource("Blue"), TextTrimming = TextTrimming.CharacterEllipsis };
    }

    private void OnToday(object sender, RoutedEventArgs e) => Go(DateOnly.FromDateTime(DateTime.Today));
    private void OnPrevious(object sender, RoutedEventArgs e) => Go(_day.AddMonths(-1));
    private void OnNext(object sender, RoutedEventArgs e) => Go(_day.AddMonths(1));

    private void Go(DateOnly day)
    {
        _day = day;
        Refresh();
    }

    private void OnNew(object sender, RoutedEventArgs e) => Edit(new CalendarEntry { Day = _day });

    private void OnEdit(object sender, RoutedEventArgs e) => Edit(((EntryRow)((FrameworkElement)sender).DataContext).Entry);

    private void Edit(CalendarEntry entry)
    {
        _editing = entry;
        TitleBox.Text = entry.Title;
        DayBox.Text = Texts.Date(entry.Day, "dd.MM.yyyy");
        TimeBox.Text = entry.Time?.ToString("HH:mm", Texts.Culture) ?? Texts.Get("Calendar_AllDay");
        PlaceBox.Text = entry.Place;
        NoteBox.Text = entry.Note;
        DeleteButton.Show(entry.Id != 0);
        DayPanel.Show(false);
        Editor.Show(true);
        TitleBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Refresh();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            Complain("Calendar_NeedTitle", TitleBox);
            return;
        }
        if (!DateOnly.TryParseExact(DayBox.Text.Trim(), ["d.M.yyyy", "d.M.yy", "d/M/yyyy", "d/M/yy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            Complain("Calendar_BadDay", DayBox);
            return;
        }
        TimeOnly? time = null;
        var text = TimeBox.Text.Trim();
        if (text != "" && text != Texts.Get("Calendar_AllDay"))
        {
            if (!TimeOnly.TryParseExact(text, ["H:mm", "H.mm", "%H"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            {
                Complain("Calendar_BadTime", TimeBox);
                return;
            }
            time = t;
        }
        _shell.State.Store.SaveEntry(_editing with
        {
            Title = TitleBox.Text.Trim(),
            Day = day,
            Time = time,
            Place = PlaceBox.Text.Trim(),
            Note = NoteBox.Text.Trim(),
        });
        Go(day);
    }

    private static void Complain(string key, Control field)
    {
        MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get(key), "triangle-alert");
        field.Focus();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (!MessageWindow.Ask(Texts.Get("Calendar_DeleteTitle"), _editing.Title, Texts.Get("Delete"), danger: true))
            return;
        _shell.State.Store.DeleteEntry(_editing.Id);
        Refresh();
    }
}
