namespace Doppelganger.Isolation.Target.Statics;

/// <summary>
/// Static extension members for a struct of the BCL: a property, a property with a setter, and an overload pair.
/// </summary>
public static class DateTimeExtensions
{
    private static DayOfWeek _firstDay = DayOfWeek.Monday;

    extension(DateTime)
    {
        public static DateTime Tomorrow => DateTime.Today.AddDays(1);

        public static DayOfWeek FirstDay
        {
            get => _firstDay;
            set => _firstDay = value;
        }

        public static DateTime StartOfMonth(int year, int month) => new(year, month, 1, 0, 0, 0, DateTimeKind.Local);

        public static DateTime StartOfMonth(DateTime date) => new(date.Year, date.Month, 1, 0, 0, 0, date.Kind);
    }
}
