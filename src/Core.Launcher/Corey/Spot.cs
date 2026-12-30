using System.Windows;

namespace Core.Launcher;

/// <summary>
/// Marks a place Corey may use: the top edge of an element. <c>local:Spot.Name="home.bar" local:Spot.Room="0.1,0.6"</c>
/// says the edge is free from 10 % to 60 % of its width, about 80 px up, at every window size. Pages promise that no
/// control is there; he promises to stay inside. <c>Spot.Tour</c> names what a step of the tour points at.
/// </summary>
public static class Spot
{
    public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached("Name", typeof(string), typeof(Spot));

    public static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(Point), typeof(Spot), new PropertyMetadata(new Point(0, 1)));

    public static readonly DependencyProperty TourProperty = DependencyProperty.RegisterAttached("Tour", typeof(string), typeof(Spot));

    /// <summary>All of it counts as something, not only the words on it: nothing flies over a part of it that looks empty.</summary>
    public static readonly DependencyProperty WholeProperty = DependencyProperty.RegisterAttached("Whole", typeof(bool), typeof(Spot));

    public static bool GetWhole(DependencyObject element) => (bool)element.GetValue(WholeProperty);

    public static void SetWhole(DependencyObject element, bool value) => element.SetValue(WholeProperty, value);

    public static string? GetName(DependencyObject element) => (string?)element.GetValue(NameProperty);

    public static void SetName(DependencyObject element, string? value) => element.SetValue(NameProperty, value);

    public static Point GetRoom(DependencyObject element) => (Point)element.GetValue(RoomProperty);

    public static void SetRoom(DependencyObject element, Point value) => element.SetValue(RoomProperty, value);

    public static string? GetTour(DependencyObject element) => (string?)element.GetValue(TourProperty);

    public static void SetTour(DependencyObject element, string? value) => element.SetValue(TourProperty, value);
}
