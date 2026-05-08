using StudyPlanner.Models;

namespace StudyPlanner.Tests;

public class ReminderTests
{
    [Fact]
    public void Reminder_CanSetAndGetTaskId()
    {
        var reminder = new Reminder { TaskId = 10 };
        Assert.Equal(10, reminder.TaskId);
    }

    [Fact]
    public void Reminder_CanSetAndGetReminderDateTime()
    {
        var reminderTime = new DateTime(2026, 6, 15, 9, 0, 0);
        var reminder = new Reminder { ReminderDateTime = reminderTime };
        Assert.Equal(reminderTime, reminder.ReminderDateTime);
    }

    [Fact]
    public void Reminder_IsSent_DefaultsFalse()
    {
        var reminder = new Reminder();
        Assert.False(reminder.IsSent);
    }

    [Fact]
    public void Reminder_CanMarkAsSent()
    {
        var reminder = new Reminder { IsSent = true };
        Assert.True(reminder.IsSent);
    }
}
