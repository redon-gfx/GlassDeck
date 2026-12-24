namespace GlassDeck.Core;

/// <summary>One cell in a calendar month grid.</summary>
public class CalendarDay
{
    public DateTime Date { get; set; }
    public bool InMonth { get; set; }
    public bool IsToday { get; set; }
}

/// <summary>
/// Pure month-grid logic for the calendar fence (no UI), so it is unit
/// testable. Weeks start on the culture's first day of week.
/// </summary>
public static class CalendarModel
{
    /// <summary>Rows of 7 days covering the month, padded with neighbour-month days.</summary>
    public static List<List<CalendarDay>> BuildMonth(
        int year, int month, DateTime today, DayOfWeek firstDayOfWeek)
    {
        DateTime first = new DateTime(year, month, 1);
        int lead = ((int)first.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
        DateTime start = first.AddDays(-lead);
        int daysInMonth = DateTime.DaysInMonth(year, month);
        int rows = (lead + daysInMonth + 6) / 7;
        List<List<CalendarDay>> weeks = new List<List<CalendarDay>>();
        for (int r = 0; r < rows; r++)
        {
            List<CalendarDay> week = new List<CalendarDay>();
            for (int c = 0; c < 7; c++)
            {
                DateTime date = start.AddDays(r * 7 + c);
                week.Add(new CalendarDay
                {
                    Date = date,
                    InMonth = date.Month == month && date.Year == year,
                    IsToday = date.Date == today.Date
                });
            }
            weeks.Add(week);
        }
        return weeks;
    }

    /// <summary>Move a (year, month) pair by delta months, clamped to 1..9999.</summary>
    public static void AddMonths(int year, int month, int delta, out int newYear, out int newMonth)
    {
        int total = (year * 12 + (month - 1)) + delta;
        if (total < 12) total = 12;                    // Jan of year 1
        if (total > 9999 * 12 + 11) total = 9999 * 12 + 11;
        newYear = total / 12;
        newMonth = total % 12 + 1;
    }
}

/// <summary>
/// Which panels show on which Windows virtual desktop. A panel with no
/// assignment (null, empty or "all") shows everywhere; an assigned panel
/// shows only on its desktop. When the current desktop is unknown (COM
/// unavailable), everything shows - never hide panels on a guess.
/// </summary>
public static class DesktopFilter
{
    public static string Normalize(string desktop)
    {
        if (string.IsNullOrWhiteSpace(desktop)) return null;
        string d = desktop.Trim().Trim('{', '}');
        if (d.Length == 0 ||
            d.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            d.Equals("clear", StringComparison.OrdinalIgnoreCase) ||
            d.Equals("null", StringComparison.OrdinalIgnoreCase))
            return null;
        Guid g;
        if (Guid.TryParse(d, out g)) return g.ToString();
        return d;
    }

    public static bool IsVisibleOn(string panelDesktop, string currentDesktopId)
    {
        string assigned = Normalize(panelDesktop);
        if (assigned == null) return true;
        string current = Normalize(currentDesktopId);
        if (current == null) return true;
        return string.Equals(assigned, current, StringComparison.OrdinalIgnoreCase);
    }
}
