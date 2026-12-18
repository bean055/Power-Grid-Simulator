using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;

namespace PowerGridSim.ViewModels;

public sealed record CalendarDayItem(
    int DayOfYear, int DayOfMonth, bool IsInMonth, bool IsStartDay, bool IsIncluded);

public partial class StartDayCalendar : ObservableObject
{
    private static readonly int[] MonthLengths =
        { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

    private static readonly string[] MonthNames =
    {
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    };

    private readonly Func<int> _getStartDay;
    private readonly Action<int> _setStartDay;
    private readonly Func<int> _getDuration;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitle))]
    private int _currentMonth = 1;

    [ObservableProperty]
    private IReadOnlyList<CalendarDayItem> _days = Array.Empty<CalendarDayItem>();

    public string MonthTitle => MonthNames[Math.Clamp(CurrentMonth, 1, 12) - 1];

    public StartDayCalendar(Func<int> getStartDay, Action<int> setStartDay, Func<int> getDuration)
    {
        _getStartDay = getStartDay;
        _setStartDay = setStartDay;
        _getDuration = getDuration;
    }

    partial void OnCurrentMonthChanged(int value) => Rebuild();

    [RelayCommand] public void PrevMonth() => CurrentMonth = CurrentMonth <= 1 ? 12 : CurrentMonth - 1;
    [RelayCommand] public void NextMonth() => CurrentMonth = CurrentMonth >= 12 ? 1 : CurrentMonth + 1;

    [RelayCommand]
    public void SelectDay(CalendarDayItem? item)
    {
        if (item is null || !item.IsInMonth) return;
        _setStartDay(item.DayOfYear);   
    }

    public void SyncToStartDay()
    {
        int day = Math.Clamp(_getStartDay(), 1, 365);
        CurrentMonth = new DateTime(2025, 1, 1).AddDays(day - 1).Month;
        Rebuild();                       
    }

    public void Rebuild()
    {
        int month = Math.Clamp(CurrentMonth, 1, 12);
        int startDay = Math.Clamp(_getStartDay(), 1, 365);
        int duration = Math.Clamp(_getDuration(), 1, 365);
        int first = MonthStartDayOfYear(month);

        var list = new List<CalendarDayItem>(42);
        int blanks = ((int)new DateTime(2025, month, 1).DayOfWeek + 6) % 7;  
        for (int i = 0; i < blanks; i++)
            list.Add(new CalendarDayItem(0, 0, false, false, false));

        for (int d = 1; d <= MonthLengths[month - 1]; d++)
        {
            int doy = first + d - 1;
            bool included = (doy - startDay + 365) % 365 < duration;   
            list.Add(new CalendarDayItem(doy, d, true, doy == startDay, included));
        }
        Days = list;
    }

    private static int MonthStartDayOfYear(int month)
    {
        int sum = 1;
        for (int m = 1; m < month; m++) sum += MonthLengths[m - 1];
        return sum;
    }
}