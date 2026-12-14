using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Nullability;

public sealed class InitializationExceptionsTests
{
    private const string Domain = """
        namespace PANiXiDA.Core.Domain.Entities
        {
            public interface IEntity;
            public class Entity : IEntity;
        }
        namespace PANiXiDA.Core.Domain.ValueObjects
        {
            public class ValueObject { public int Inherited { get; } }
        }
        public class HeroCombatStats : ValueObject { public int Attack { get; } private int Defense { get; } }
        public class HeroName : ValueObject
        {
            public string Name { get; }
            public static string Other { get; }
            public int this[int index] => index;
        }
        """;

    private const string EntityFramework = """
        namespace Microsoft.EntityFrameworkCore
        {
            public class DbContext;
            public class DbSet<T>;
        }
        """;

    [Theory(DisplayName = "Only context sets and direct entity initialization qualify for an exception")]
    [InlineData(
        "private Sample(int _) : this() { Stats = null!; } public HeroCombatStats Stats { get; private set; }",
        false)]
    [InlineData(
        "private Sample(int _) : this() { this.Stats = (default!); } public HeroCombatStats Stats { get; private set; }",
        false)]
    [InlineData(
        "public Sample(int _) : this() { Stats = null!; } public HeroCombatStats Stats { get; private set; }",
        true)]
    [InlineData("public void Reset() { Stats = null!; } public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) : this() { Name = null!; } public HeroName Name { get; private set; }", true)]
    [InlineData(
        "private Sample(Sample other) : this() { other.Stats = null!; } public HeroCombatStats Stats { get; private set; }",
        true)]
    [InlineData(
        "private Sample(int _) : this() { void Reset() { Stats = null!; } Reset(); } public HeroCombatStats Stats { get; private set; }",
        true)]
    [InlineData("public HeroCombatStats Stats { get; private set; } = null!;", true)]
    [InlineData("private Sample(int _) : this() { Stats = null!; } public HeroCombatStats Stats { get; set; }", true)]
    [InlineData(
        "private Sample(int _) : this() { Stats = null!; } public static HeroCombatStats Stats { get; private set; }",
        true)]
    [InlineData("private Sample(int _) : this() { _stats = null!; } private HeroCombatStats _stats;", true)]
    [InlineData("public DbSet<Hero> Heroes { get; set; } = null!;", true)]
    [InlineData("public sealed class Context : DbContext { public DbSet<Hero> Heroes { get; set; } = null!; }", false)]
    [InlineData(
        "public sealed class Context : DbContext { public DbSet<Hero> Heroes { get; set; } = (default!); }",
        false)]
    [InlineData("public sealed class Context : DbContext { public string Name { get; set; } = null!; }", true)]
    [InlineData(
        "public sealed class Context : DbContext { public static DbSet<Hero> Heroes { get; set; } = null!; }",
        true)]
    [InlineData(
        "public sealed class Context : DbContext { public DbSet<Hero> Heroes { get; set; } public void Reset() { Heroes = null!; } }",
        true)]
    [InlineData("public sealed class Context : DbContext { public DbSet<Hero> Heroes => null!; }", true)]
    [InlineData("public sealed class Context : DbContext { public DbSet<Hero> Heroes = null!; }", true)]
    [InlineData("static Sample() { Stats = null!; } public static HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) { Action reset = () => Stats = null!; } public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) { if (_ > 0) { Stats = null!; } } public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) => Stats = null!; public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) { Stats ??= null!; } public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) { Stats = (HeroCombatStats)null!; } public HeroCombatStats Stats { get; private set; }", true)]
    [InlineData("private Sample(int _) { Stats = ((HeroCombatStats)null)!; } public HeroCombatStats Stats { get; private set; }", false)]
    [InlineData("private Sample(int _) { Stats = null!; } public HeroCombatStats Stats { get; }", true)]
    [InlineData("private Sample(int _) { Stats = null!; } public Hero Stats { get; private set; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { get; private set; } = null!; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { private get; set; } = null!; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { get; } = null!; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { get => field; set; } = null!; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { get; set { field = value; } } = null!; }", true)]
    [InlineData("public class Context : DbContext { public DbSet<Hero> Heroes { get; set; } = (DbSet<Hero>)null!; }", true)]
    public async Task Initialization(string member, bool expected)
    {
        var source = $$"""
            #nullable enable
            using Microsoft.EntityFrameworkCore;
            using PANiXiDA.Core.Domain.Entities;
            using PANiXiDA.Core.Domain.ValueObjects;
            {{EntityFramework}}
            {{Domain}}
            public class Hero;
            public sealed class Sample : Entity
            {
                public Sample() { }
                {{member}}
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Select(item => item.Id).ShouldBe(expected ? [CoreDiagnosticIds.SuppressedNull] : Array.Empty<string>());
    }

    [Theory(DisplayName = "Matching short names cannot substitute for either context symbol")]
    [InlineData("Microsoft.EntityFrameworkCore.DbContext", "Microsoft.EntityFrameworkCore.DbSet<int>", false)]
    [InlineData("DbContext", "Microsoft.EntityFrameworkCore.DbSet<int>", true)]
    [InlineData("Microsoft.EntityFrameworkCore.DbContext", "DbSet<int>", true)]
    public async Task ContextIdentity(string context, string set, bool expected)
    {
        var source = $$"""
            {{EntityFramework}}
            class DbContext;
            class DbSet<T>;
            class Context : {{context}}
            {
                public {{set}} Items { get; set; } = null!;
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Select(item => item.Id).ShouldBe(expected ? [CoreDiagnosticIds.SuppressedNull] : Array.Empty<string>());
    }

    [Theory(DisplayName = "The entity exception needs both domain symbols and no EF reference")]
    [InlineData("Entity", "HeroCombatStats", false)]
    [InlineData("Other.IEntity", "HeroCombatStats", true)]
    [InlineData("Entity", "Other.ValueObject", true)]
    public async Task DomainIdentity(string owner, string type, bool expected)
    {
        var source = $$"""
            using PANiXiDA.Core.Domain.Entities;
            using PANiXiDA.Core.Domain.ValueObjects;
            {{Domain}}
            namespace Other
            {
                public interface IEntity;
                public class ValueObject { public int A { get; } public int B { get; } }
            }
            class Sample : {{owner}}
            {
                public {{type}} Stats { get; private set; }
                private Sample() { this.Stats = null!; }
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Select(item => item.Id).ShouldBe(expected ? [CoreDiagnosticIds.SuppressedNull] : Array.Empty<string>());
    }

    [Fact(DisplayName = "A private setter on a base class is not an assignment to the declaring entity")]
    public async Task InheritedProperty()
    {
        var source = $$"""
            using PANiXiDA.Core.Domain.Entities;
            using PANiXiDA.Core.Domain.ValueObjects;
            {{Domain}}
            class Parent : Entity
            {
                public HeroCombatStats Stats { get; private set; }
                class Child : Parent
                {
                    private Child() { Stats = null!; }
                }
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.SuppressedNull);
    }

    [Fact(DisplayName = "Neither initialization pattern is exempt without the corresponding metadata symbols")]
    public async Task MissingContracts()
    {
        const string source = """
            class DbContext;
            class DbSet<T>;
            interface IEntity;
            class ValueObject { public int A { get; } public int B { get; } }
            class Context : DbContext { public DbSet<int> Items { get; set; } = default!; }
            class Sample : IEntity
            {
                public ValueObject Stats { get; private set; }
                private Sample() { Stats = null!; }
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.SuppressedNull);
        diagnostics.Select(Text).ShouldBe(["default!", "null!"]);
    }
}
