using StudyPlanner.Models;

namespace StudyPlanner.Tests;

public class ModuleTests
{
    [Fact]
    public void Module_CanSetAndGetModuleName()
    {
        var module = new Module { ModuleName = "Introduction to Programming" };
        Assert.Equal("Introduction to Programming", module.ModuleName);
    }

    [Fact]
    public void Module_CanSetAndGetModuleCode()
    {
        var module = new Module { ModuleCode = "CS101" };
        Assert.Equal("CS101", module.ModuleCode);
    }

    [Fact]
    public void Module_CanSetAndGetUserId()
    {
        var module = new Module { UserId = 42 };
        Assert.Equal(42, module.UserId);
    }

    [Fact]
    public void Module_CanSetAndGetModuleId()
    {
        var module = new Module { ModuleId = 7 };
        Assert.Equal(7, module.ModuleId);
    }
}
