using System;
using System.IO;
using System.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TeenGuard.Core.Enforcement;

namespace TeenGuard.Core.Tests;

[TestClass]
public sealed class AppLockerPolicyParserTests
{
    private const string SampleRule = """
        <FilePathRule
            Id="11111111-1111-1111-1111-111111111111"
            Name="Test rule"
            Description=""
            UserOrGroupSid="S-1-1-0"
            Action="Allow">
            <Conditions>
                <FilePathCondition
                    Path="C:\Test\TestGame.exe"/>
            </Conditions>
        </FilePathRule>
        """;

    // ==================== POLICY MODES ====================

    [TestMethod]

    [DataRow(
        "AuditOnly",
        true,
        AppLockerPolicyState.AuditOnly)]

    [DataRow(
        "Enabled",
        true,
        AppLockerPolicyState.EnforcedPolicy)]

    [DataRow(
        "NotConfigured",
        true,
        AppLockerPolicyState.EnforcedPolicy)]

    [DataRow(
        "NotConfigured",
        false,
        AppLockerPolicyState.NotConfigured)]

    [DataRow(
        "Enabled",
        false,
        AppLockerPolicyState.NotConfigured)]

    [DataRow(
        "AuditOnly",
        false,
        AppLockerPolicyState.NotConfigured)]

    [DataRow(
        "FutureMode",
        true,
        AppLockerPolicyState.Unknown)]

    public void PolicyMode_IsInterpretedCorrectly(
        string mode,
        bool hasRules,
        AppLockerPolicyState expectedState)
    {
        string rules =
            hasRules
                ? SampleRule
                : string.Empty;

        string xml = $"""
            <AppLockerPolicy Version="1">
                <RuleCollection
                    Type="Exe"
                    EnforcementMode="{mode}">
                    {rules}
                </RuleCollection>
            </AppLockerPolicy>
            """;

        AppLockerPolicySummary result =
            AppLockerPolicyParser.Parse(xml);

        Assert.AreEqual(
            expectedState,
            result.State);

        Assert.AreEqual(
            mode,
            result.RawMode);

        Assert.AreEqual(
            hasRules ? 1 : 0,
            result.RuleCount);
    }

    // ==================== MISSING COLLECTION ====================

    [TestMethod]
    public void MissingExeCollection_IsNotConfigured()
    {
        const string xml = """
            <AppLockerPolicy Version="1">

                <RuleCollection
                    Type="Msi"
                    EnforcementMode="Enabled"/>

                <RuleCollection
                    Type="Script"
                    EnforcementMode="AuditOnly"/>

            </AppLockerPolicy>
            """;

        var result =
            AppLockerPolicyParser.Parse(xml);

        Assert.AreEqual(
            AppLockerPolicyState.NotConfigured,
            result.State);

        Assert.AreEqual(
            0,
            result.RuleCount);
    }

    // ==================== INVALID STRUCTURE ====================

    [TestMethod]
    public void DuplicateExeCollections_AreRejected()
    {
        const string xml = """
            <AppLockerPolicy Version="1">

                <RuleCollection
                    Type="Exe"
                    EnforcementMode="Enabled"/>

                <RuleCollection
                    Type="Exe"
                    EnforcementMode="AuditOnly"/>

            </AppLockerPolicy>
            """;

        Assert.ThrowsExactly<InvalidDataException>(
            () => AppLockerPolicyParser.Parse(xml));
    }

    // ==================== XML SECURITY ====================

    [TestMethod]
    public void DocumentTypeDeclaration_IsRejected()
    {
        const string xml = """
            <!DOCTYPE AppLockerPolicy [
                <!ENTITY test "Unexpected entity">
            ]>
            <AppLockerPolicy Version="1">
                &test;
            </AppLockerPolicy>
            """;

        Assert.ThrowsExactly<XmlException>(
            () => AppLockerPolicyParser.Parse(xml));
    }
}