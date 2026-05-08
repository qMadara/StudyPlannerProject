using StudyPlanner.Models;

namespace StudyPlanner.Tests;

public class TaskItemTests
{
    [Fact]
    public void TaskItem_CanSetAndGetTitle()
    {
        var task = new TaskItem { Title = "Write Essay" };
        Assert.Equal("Write Essay", task.Title);
    }

    [Fact]
    public void TaskItem_CanSetAndGetStatus()
    {
        var task = new TaskItem { Status = "In Progress" };
        Assert.Equal("In Progress", task.Status);
    }

    [Fact]
    public void TaskItem_CanSetAndGetPriority()
    {
        var task = new TaskItem { Priority = "High" };
        Assert.Equal("High", task.Priority);
    }

    [Fact]
    public void TaskItem_CanSetAndGetDueDate()
    {
        var due = new DateTime(2026, 6, 1, 12, 0, 0);
        var task = new TaskItem { DueDate = due };
        Assert.Equal(due, task.DueDate);
    }

    [Fact]
    public void TaskItem_CanSetAndGetCreatedAt()
    {
        var created = new DateTime(2026, 5, 1);
        var task = new TaskItem { CreatedAt = created };
        Assert.Equal(created, task.CreatedAt);
    }

    [Fact]
    public void TaskItem_CanSetAndGetDescription()
    {
        var task = new TaskItem { Description = "Write a 2000-word essay on climate change." };
        Assert.Equal("Write a 2000-word essay on climate change.", task.Description);
    }

    [Fact]
    public void TaskItem_CanLinkToModule()
    {
        var task = new TaskItem { ModuleId = 5 };
        Assert.Equal(5, task.ModuleId);
    }

    [Fact]
    public void TaskItem_CanLinkToSyllabusTopic()
    {
        var task = new TaskItem { SyllabusTopicId = 3 };
        Assert.Equal(3, task.SyllabusTopicId);
    }
}
