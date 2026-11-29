using Doppelganger.Isolation.Target.Statics;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that calls static extension members through the types they extend, as in <c>DateTime.Tomorrow</c>.
/// </summary>
public class Planner(string folder)
{
    public DateTime NextRun() => DateTime.Tomorrow;

    public DateTime MonthStart(int year, int month) => DateTime.StartOfMonth(year, month);

    public DateTime MonthStart(DateTime date) => DateTime.StartOfMonth(date);

    public DayOfWeek FirstDay() => DateTime.FirstDay;

    public void ChangeFirstDay(DayOfWeek day) => DateTime.FirstDay = day;

    public string Load(string name) => File.ReadAllJson(Path.Combine(folder, name));

    public string? TryLoad(string name) => File.TryReadAllJson(Path.Combine(folder, name), out var json) ? json : null;

    public decimal? TryInverse(string currency) => ExchangeRates.TryInverse(currency, out var rate) ? rate : null;

    public void Save(string name, string json) => File.WriteAllJson(Path.Combine(folder, name), json);

    public decimal Inverse(string currency) => ExchangeRates.Inverse(currency);

    public decimal Inverse(string from, string to) => ExchangeRates.Inverse(from, to);

    public string Theme() => AppSettings.Theme;

    public void Reset() => AppSettings.Reset();
}
