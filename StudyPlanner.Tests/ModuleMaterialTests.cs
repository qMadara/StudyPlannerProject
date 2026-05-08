using StudyPlanner.Models;

namespace StudyPlanner.Tests;

public class ModuleMaterialTests
{
    [Fact]
    public void ModuleMaterial_CanSetAndGetTitle()
    {
        var material = new ModuleMaterial { Title = "Week 1 Lecture Slides" };
        Assert.Equal("Week 1 Lecture Slides", material.Title);
    }

    [Fact]
    public void ModuleMaterial_CanSetAndGetMaterialType()
    {
        var material = new ModuleMaterial { MaterialType = "Lecture Slides" };
        Assert.Equal("Lecture Slides", material.MaterialType);
    }

    [Fact]
    public void ModuleMaterial_CanSetAndGetRawText()
    {
        var material = new ModuleMaterial { RawText = "Introduction to algorithms and data structures." };
        Assert.Equal("Introduction to algorithms and data structures.", material.RawText);
    }

    [Fact]
    public void ModuleMaterial_CanSetAndGetFilePath()
    {
        var material = new ModuleMaterial { FilePath = "/uploads/week1.pdf" };
        Assert.Equal("/uploads/week1.pdf", material.FilePath);
    }

    [Fact]
    public void ModuleMaterial_CanSetAndGetUploadDate()
    {
        var uploaded = new DateTime(2026, 5, 1);
        var material = new ModuleMaterial { UploadDate = uploaded };
        Assert.Equal(uploaded, material.UploadDate);
    }

    [Fact]
    public void ModuleMaterial_CanSetAndGetFileName()
    {
        var material = new ModuleMaterial { FileName = "week1-slides.pptx" };
        Assert.Equal("week1-slides.pptx", material.FileName);
    }

    [Fact]
    public void ModuleMaterial_CanLinkToModule()
    {
        var material = new ModuleMaterial { ModuleId = 3 };
        Assert.Equal(3, material.ModuleId);
    }

    [Fact]
    public void ModuleMaterial_MaterialType_DefaultsToOther()
    {
        var material = new ModuleMaterial();
        Assert.Equal("Other", material.MaterialType);
    }
}
