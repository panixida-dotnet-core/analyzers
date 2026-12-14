using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.Nullability;

internal sealed class InitializationExceptions(Compilation compilation)
{
    private const string DbContextName = "Microsoft.EntityFrameworkCore.DbContext";
    private const string DbSetName = "Microsoft.EntityFrameworkCore.DbSet`1";
    private const string EntityName = "PANiXiDA.Core.Domain.Entities.IEntity";
    private const string ValueObjectName = "PANiXiDA.Core.Domain.ValueObjects.ValueObject";
    private const int MinimumComplexProperties = 2;

    private readonly INamedTypeSymbol? dbContext = compilation.GetTypeByMetadataName(DbContextName);
    private readonly INamedTypeSymbol? dbSet = compilation.GetTypeByMetadataName(DbSetName);
    private readonly INamedTypeSymbol? entity = compilation.GetTypeByMetadataName(EntityName);
    private readonly INamedTypeSymbol? valueObject = compilation.GetTypeByMetadataName(ValueObjectName);

    internal bool Allows(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
        {
            expression = parentheses;
        }

        return expression.Parent switch
        {
            EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } =>
                IsContextSet(property, model, token),
            AssignmentExpressionSyntax assignment when assignment.Right == expression &&
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                assignment.Parent is ExpressionStatementSyntax { Parent: BlockSyntax { Parent: ConstructorDeclarationSyntax } } =>
                IsEntityInitialization(assignment, model, token),
            _ => false
        };
    }

    private bool IsContextSet(PropertyDeclarationSyntax declaration, SemanticModel model, CancellationToken token) =>
        model.GetDeclaredSymbol(declaration, token) is
        {
            IsStatic: false,
            GetMethod.DeclaredAccessibility: Accessibility.Public,
            SetMethod.DeclaredAccessibility: Accessibility.Public
        } property &&
        declaration.AccessorList!.Accessors.All(accessor => accessor is { Body: null, ExpressionBody: null }) &&
        SymbolEqualityComparer.Default.Equals(property.Type.OriginalDefinition, dbSet) &&
        InheritsFrom(property.ContainingType, dbContext);

    private bool IsEntityInitialization(AssignmentExpressionSyntax assignment, SemanticModel model, CancellationToken token) =>
        model.GetEnclosingSymbol(assignment.SpanStart, token) is IMethodSymbol
        {
            MethodKind: MethodKind.Constructor,
            DeclaredAccessibility: Accessibility.Private
        } constructor &&
        model.GetOperation(assignment.Left, token) is IPropertyReferenceOperation
        {
            Instance: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance },
            Property: { IsStatic: false, SetMethod.DeclaredAccessibility: Accessibility.Private } target
        } &&
        SymbolEqualityComparer.Default.Equals(target.ContainingType, constructor.ContainingType) &&
        target.ContainingType.AllInterfaces.Any(type => SymbolEqualityComparer.Default.Equals(type, entity)) &&
        InheritsFrom(target.Type, valueObject) &&
        target.Type.GetMembers().OfType<IPropertySymbol>()
            .Count(property => !property.IsStatic && !property.IsIndexer && !property.IsImplicitlyDeclared) >= MinimumComplexProperties;

    private static bool InheritsFrom(ITypeSymbol type, INamedTypeSymbol? expected)
    {
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, expected))
            {
                return true;
            }
        }

        return false;
    }
}
