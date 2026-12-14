using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PANiXiDA.Core.Analyzers.Conventions.Ordering;

internal static class MemberRank
{
    internal static (Group Kind, Visibility Access, bool Instance, bool Mutable) Get(
        MemberDeclarationSyntax member, TypeDeclarationSyntax type) =>
        (Kind(member), Access(member, type), !member.Modifiers.Any(SyntaxKind.StaticKeyword),
            member is not FieldDeclarationSyntax || !member.Modifiers.Any(SyntaxKind.ReadOnlyKeyword));

    private static Group Kind(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field when field.Modifiers.Any(SyntaxKind.ConstKeyword) => Group.Constant,
        FieldDeclarationSyntax => Group.Field,
        ConstructorDeclarationSyntax => Group.Constructor,
        DestructorDeclarationSyntax => Group.Destructor,
        EventDeclarationSyntax or EventFieldDeclarationSyntax => Group.Event,
        PropertyDeclarationSyntax => Group.Property,
        IndexerDeclarationSyntax => Group.Indexer,
        MethodDeclarationSyntax => Group.Method,
        OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax => Group.Operator,
        _ => Group.NestedType
    };

    private static Visibility Access(MemberDeclarationSyntax member, TypeDeclarationSyntax type)
    {
        var modifiers = member.Modifiers;
        if (modifiers.Any(SyntaxKind.PublicKeyword) ||
            member is ConstructorDeclarationSyntax && modifiers.Any(SyntaxKind.StaticKeyword) ||
            member is MethodDeclarationSyntax { ExplicitInterfaceSpecifier: not null } or
                BasePropertyDeclarationSyntax { ExplicitInterfaceSpecifier: not null } or
                OperatorDeclarationSyntax { ExplicitInterfaceSpecifier: not null } or
                ConversionOperatorDeclarationSyntax { ExplicitInterfaceSpecifier: not null })
        {
            return Visibility.Public;
        }

        if (modifiers.Any(SyntaxKind.ProtectedKeyword))
        {
            if (modifiers.Any(SyntaxKind.InternalKeyword))
            {
                return Visibility.ProtectedInternal;
            }

            return modifiers.Any(SyntaxKind.PrivateKeyword) ? Visibility.PrivateProtected : Visibility.Protected;
        }

        if (modifiers.Any(SyntaxKind.InternalKeyword))
        {
            return Visibility.Internal;
        }

        return type is InterfaceDeclarationSyntax && !modifiers.Any(SyntaxKind.PrivateKeyword)
            ? Visibility.Public
            : Visibility.Private;
    }

    internal enum Group
    {
        Constant,
        Field,
        Constructor,
        Destructor,
        Event,
        Property,
        Indexer,
        Method,
        Operator,
        NestedType
    }

    internal enum Visibility
    {
        Public,
        Internal,
        ProtectedInternal,
        Protected,
        PrivateProtected,
        Private
    }
}
