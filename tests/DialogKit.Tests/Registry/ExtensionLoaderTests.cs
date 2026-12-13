using System;
using System.Linq;
using System.Reflection;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Registry;

public class LoaderConditionA : IConditionHandler
{
    public string Type => "loader_a";
    public string Description => "a";
    public ParamSchema Schema => ParamSchema.Empty;
    public bool Evaluate(ParamBag parameters, DialogContext context) => true;
}

public class LoaderExtA : IDialogExtension
{
    public string Id => "loader.a";
    public void Register(IDialogExtensionRegistry registry) => registry.AddCondition(new LoaderConditionA());
}

/// <summary>Registers the same condition type as <see cref="LoaderExtA"/> under another id.</summary>
public class LoaderExtDuplicate : IDialogExtension
{
    public string Id => "loader.dup";
    public void Register(IDialogExtensionRegistry registry) => registry.AddCondition(new LoaderConditionA());
}

public abstract class LoaderExtAbstract : IDialogExtension
{
    public string Id => "loader.abstract";
    public abstract void Register(IDialogExtensionRegistry registry);
}

public class LoaderExtNoCtor : IDialogExtension
{
    public LoaderExtNoCtor(int x) { }
    public string Id => "loader.noctor";
    public void Register(IDialogExtensionRegistry registry) { }
}

public class LoaderNotAnExtension { }

public class ExtensionLoaderTests
{
    private static readonly Assembly[] Here = { typeof(ExtensionLoaderTests).Assembly };

    [Fact]
    public void ResolvesFullNameAndAssemblyQualifiedName()
    {
        var r = ExtensionLoader.FromTypeNames(
            new[] { typeof(LoaderExtA).FullName!, "  ", typeof(LoaderExtA).AssemblyQualifiedName! }, Here);
        Assert.Equal(2, r.Extensions.Count);
        Assert.All(r.Extensions, e => Assert.IsType<LoaderExtA>(e));
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void BadEntriesAreReportedAndGoodOnesStillLoad()
    {
        var r = ExtensionLoader.FromTypeNames(new[]
        {
            "No.Such.Type", typeof(LoaderExtAbstract).FullName!, typeof(LoaderExtNoCtor).FullName!,
            typeof(LoaderNotAnExtension).FullName!, typeof(LoaderExtA).FullName!,
        }, Here);
        Assert.Single(r.Extensions);
        Assert.Equal(4, r.Errors.Count);
        Assert.Contains(r.Errors, e => e.Contains("No.Such.Type"));
        Assert.Contains(r.Errors, e => e.Contains("abstract", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(r.Errors, e => e.Contains("parameterless"));
        Assert.Contains(r.Errors, e => e.Contains("IDialogExtension"));
    }

    [Fact]
    public void ConstructorThatThrowsIsAnError()
    {
        var r = ExtensionLoader.FromTypeNames(new[] { typeof(LoaderExtThrows).FullName! }, Here);
        Assert.Empty(r.Extensions);
        Assert.Single(r.Errors);
    }

    [Fact]
    public void DllLoadingInstantiatesEveryPublicExtension()
    {
        var path = typeof(ExtensionLoaderTests).Assembly.Location;
        var r = ExtensionLoader.FromAssemblyFiles(new[] { path });
        Assert.Contains(r.Extensions, e => e is LoaderExtA);
        Assert.DoesNotContain(r.Extensions, e => e is LoaderExtNoCtor);
    }

    [Fact]
    public void MissingDllIsAnError()
    {
        var r = ExtensionLoader.FromAssemblyFiles(new[] { "C:/definitely/missing.dll", "" });
        Assert.Empty(r.Extensions);
        Assert.Single(r.Errors);
        Assert.Contains("missing.dll", r.Errors[0]);
    }

    [Fact]
    public void CreateWithAddsBuiltinsAndExtensions()
    {
        var registry = DialogExtensionRegistry.CreateWith(new IDialogExtension[] { new LoaderExtA() });
        Assert.NotNull(registry.GetCondition("loader_a"));
        Assert.NotNull(registry.GetCondition("quest_state"));
    }

    [Fact]
    public void CreateWithReportsDuplicatesInsteadOfThrowing()
    {
        var registry = DialogExtensionRegistry.CreateWith(
            new IDialogExtension[] { new LoaderExtA(), new LoaderExtDuplicate(), new LoaderExtA() }, out var errors);
        Assert.NotNull(registry.GetCondition("loader_a"));
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Contains("loader.dup"));
        Assert.Contains(errors, e => e.Contains("loader.a"));
    }
}

public class LoaderExtThrows : IDialogExtension
{
    public LoaderExtThrows() => throw new InvalidOperationException("boom");
    public string Id => "loader.throws";
    public void Register(IDialogExtensionRegistry registry) { }
}
