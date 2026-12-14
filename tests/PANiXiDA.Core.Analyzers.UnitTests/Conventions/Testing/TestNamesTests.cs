using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.XunitWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Testing;

public sealed class TestNamesTests
{
    [Theory(DisplayName = "A literal must satisfy the ASCII description pattern and exact method condition")]
    [InlineData("Reader should écho when request is valid")]
    [InlineData("Reader should ~act when request is valid")]
    [InlineData("Reader should Return data when request is valid")]
    [InlineData("Reader Should return data when request is valid")]
    [InlineData("Reader should return data when Request is valid")]
    [InlineData("Reader should return data when request is Valid")]
    [InlineData("Reader should return data when request is missing")]
    [InlineData("Reader should return data when request is valid.")]
    [InlineData("Reader should return data when request is valid ")]
    [InlineData("Reader should return data when request is valid\n")]
    [InlineData("1 reader should return data when request is valid")]
    [InlineData("[Reader] should return data when request is valid")]
    [InlineData("Клиент should return data when request is valid")]
    [InlineData("Reader should return données when request is valid")]
    [InlineData("Reader should return \\data when request is valid")]
    [InlineData("Reader should return\tdata when request is valid")]
    [InlineData("Reader should when request is valid")]
    [InlineData("Reader should  return data when request is valid")]
    [InlineData("Reader when request is valid")]
    public async Task InvalidDescription(string displayName)
    {
        var diagnostics = await CheckMethod(description: displayName);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDescription]);
    }

    [Theory(DisplayName = "PascalCase breaks before new words and after digits but keeps acronyms and adjoining numbers")]
    [InlineData("HTTPServerIsReady", "http server is ready")]
    [InlineData("OAuth2TokenExpires", "o auth2 token expires")]
    [InlineData("ApiV2IsUsed", "api v2 is used")]
    [InlineData("URLContainsHTTP2", "url contains http2")]
    [InlineData("A", "a")]
    public async Task Condition(string suffix, string condition)
    {
        var diagnostics = await CheckMethod("API2_Should_Return404_When_" + suffix,
            "API [v2] should 404 when " + condition);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "The description policy matches syntax without interpreting English prose")]
    [InlineData("x should y when request is valid")]
    [InlineData("Reader should Wait should continue when request is valid")]
    [InlineData("Reader should stop when Required when request is valid")]
    [InlineData("Reader should return data! when request is valid")]
    public async Task ValidDescription(string displayName)
    {
        var diagnostics = await CheckMethod(description: displayName);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "The name template requires three uppercase ASCII segments with the exact delimiters")]
    [InlineData("read_Should_ReturnData_When_RequestIsValid")]
    [InlineData("Read_Should_returnData_When_RequestIsValid")]
    [InlineData("Read_Should_ReturnData_When_requestIsValid")]
    [InlineData("Read_should_ReturnData_When_RequestIsValid")]
    [InlineData("Read_Should_Return_Data_When_RequestIsValid")]
    [InlineData("Réad_Should_ReturnData_When_RequestIsValid")]
    public async Task InvalidMethodName(string name)
    {
        var diagnostics = await CheckMethod(name: name);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestMethodName]);
    }

    [Fact(DisplayName = "The condition delimiter alone does not start a word")]
    public async Task EmptyCondition()
    {
        var diagnostics = await CheckMethod(name: "Read_Should_Work_When_", description: "Reader should work when ");

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDescription, CoreDiagnosticIds.TestMethodName]);
    }

    [Theory(DisplayName = "A missing, empty or mismatched condition can also invalidate the description")]
    [InlineData("Read")]
    [InlineData("Read_Should_ReturnData_when_RequestIsValid")]
    [InlineData("Read_Should_ReturnData_When_")]
    [InlineData("Read_Should_ReturnData_When_Input_When_RequestIsValid")]
    public async Task InvalidMethodAndCondition(string name)
    {
        var diagnostics = await CheckMethod(name: name);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDescription, CoreDiagnosticIds.TestMethodName]);
    }
}
