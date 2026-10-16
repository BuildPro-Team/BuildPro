using BuildPro.Application.Modules;

namespace BuildPro.UnitTests.Modules;

public sealed class BuildProModulesTests
{
    [Fact]
    public void Catalog_contains_the_ten_documented_module_boundaries_with_unique_ids()
    {
        Assert.Equal(10, BuildProModules.All.Count);
        Assert.Equal(
            BuildProModules.All.Count,
            BuildProModules.All.Select(module => module.Id).Distinct().Count());
        Assert.Contains(BuildProModules.All, module => module.Id == "rfq-sourcing");
        Assert.Contains(BuildProModules.All, module => module.Id == "delivery-receiving");
    }
}
