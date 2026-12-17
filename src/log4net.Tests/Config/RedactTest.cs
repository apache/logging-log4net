#region Apache License
//
// Licensed to the Apache Software Foundation (ASF) under one or more 
// contributor license agreements. See the NOTICE file distributed with
// this work for additional information regarding copyright ownership. 
// The ASF licenses this file to you under the Apache License, Version 2.0
// (the "License"); you may not use this file except in compliance with 
// the License. You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
#endregion

using System;
using System.Collections.Generic;
using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Repository;
using log4net.Util;
using NUnit.Framework;

namespace log4net.Tests.Config;

/// <summary>
/// Tests that the configurator keeps secrets out of its own messages.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class RedactTest
{
  private const string Password = "Sup3rS3cretPw";
  private const string ConnectionString = "Server=db.example.invalid;User Id=sa;Password=" + Password;
  private const string UnclosedPassword = "Sup3r${S3cretPw";

  /// <summary>
  /// Internal debugging is the documented first troubleshooting step, and it used to echo every
  /// configured value, secrets included.
  /// </summary>
  [Test]
  public void SecretValuesAreNotEchoedByInternalDebugging()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="SmtpAppender" type="log4net.Appender.SmtpAppender">
          <to value="dest@example.invalid" />
          <password value="{Password}" />
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="SmtpAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Setting Property [Password]"), "internal debugging was off");
    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    // A value that is not a secret is still echoed, so the output stays useful.
    Assert.That(reported, Does.Contain("dest@example.invalid"));
  }

  /// <summary>A connection string keeps the server it names, so it can still be checked.</summary>
  [Test]
  public void AConnectionStringKeepsOnlyTheKeywordsThatNameTheServer()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="AdoNetAppender" type="log4net.Appender.AdoNetAppender">
          <connectionString value="{ConnectionString}" />
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="AdoNetAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain("db.example.invalid"));
  }

  /// <summary>
  /// The provider type and the lookup key are the first things read when configuration fails, so
  /// neither may be hidden by the connection string rule.
  /// </summary>
  [Test]
  public void AParameterOfTheConnectionFamilyThatIsNoSecretSurvives()
  {
    string reported = Configure("""
      <log4net>
        <appender name="AdoNetAppender" type="log4net.Appender.AdoNetAppender">
          <connectionType value="System.Data.SqlClient.SqlConnection, System.Data" />
          <connectionStringName value="myDatabase" />
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="AdoNetAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain(
      "Setting Property [ConnectionType] to String value [System.Data.SqlClient.SqlConnection, System.Data]"));
    Assert.That(reported, Does.Contain("Setting Property [ConnectionStringName] to String value [myDatabase]"));
  }

  /// <summary>
  /// A <c>${</c> without a closing brace fails the expansion, and the error quoted the whole value.
  /// </summary>
  [Test]
  public void AnUnclosedVariableReferenceDoesNotEchoASecret()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="SmtpAppender" type="log4net.Appender.SmtpAppender">
          <password value="{UnclosedPassword}" />
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="SmtpAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Could not create Appender [SmtpAppender]"));
    Assert.That(reported, !Contains.Substring(UnclosedPassword).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain(
      "Cannot expand parameter [password] on object [log4net.Appender.SmtpAppender]: the value [*****] has a ${ without a closing brace."));
  }

  /// <summary>
  /// The error still quotes a value that is no secret, so the typo can be found.
  /// </summary>
  [Test]
  public void AnUnclosedVariableReferenceStillShowsAValueThatIsNoSecret()
  {
    string reported = Configure("""
      <log4net>
        <appender name="SmtpAppender" type="log4net.Appender.SmtpAppender">
          <to value="dest${example.invalid" />
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="SmtpAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Cannot expand parameter [to]"));
    Assert.That(reported, Does.Contain("dest${example.invalid"));
  }

  /// <summary>
  /// A <see cref="PatternString"/> is parsed before its value is reported, and the parser reported its literal text.
  /// </summary>
  [TestCase(Password)]
  [TestCase("%literal{" + Password + "}")]
  public void APatternStringSecretIsNotEchoedByThePatternParser(string password)
  {
    string reported = Configure($$"""
      <log4net>
        <appender name="AdoNetAppender" type="log4net.Appender.AdoNetAppender">
          <connectionString type="log4net.Util.PatternString"
            value="Server=%env{LOG4NET_TEST_DB_HOST};User Id=sa;Password={{password}}" />
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%level - %message" />
          </layout>
        </appender>
        <root>
          <appender-ref ref="AdoNetAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Converter [env] Option [LOG4NET_TEST_DB_HOST]"), "the pattern was not parsed");
    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain("Converter [literal] Option [*****]"));
    // The value itself is complete: only the messages hide the text.
    Assert.That(reported, Does.Contain("user id=sa;password=*****"));
    // The literal text of a layout is no secret and still shows.
    Assert.That(reported, Does.Contain("Converter [literal] Option [ - ]"));
  }

  /// <summary>
  /// The pattern of a secret can be a nested parameter, whose own name says nothing.
  /// </summary>
  [Test]
  public void AParameterInsideASecretIsNotEchoed()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="SmtpAppender" type="log4net.Appender.SmtpAppender">
          <param name="Password" type="log4net.Util.PatternString">
            <conversionPattern value="{Password}" />
          </param>
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%message%newline" />
          </layout>
        </appender>
        <root>
          <appender-ref ref="SmtpAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    // The nested parameter is still set and reported, without its value.
    Assert.That(reported, Does.Contain("Setting Property [ConversionPattern] to String value [*****]"));
    // The same parameter outside a secret still shows.
    Assert.That(reported, Does.Contain("Setting Property [ConversionPattern] to String value [%message%newline]"));
  }

  /// <summary>
  /// The error for a <c>${</c> without a closing brace hides the value inside a secret too.
  /// </summary>
  [Test]
  public void AnUnclosedVariableReferenceInsideASecretIsNotEchoed()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="SmtpAppender" type="log4net.Appender.SmtpAppender">
          <password type="log4net.Util.PatternString">
            <conversionPattern value="{UnclosedPassword}" />
          </password>
          <layout type="log4net.Layout.PatternLayout" />
        </appender>
        <root>
          <appender-ref ref="SmtpAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(UnclosedPassword).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain("Cannot expand parameter [conversionPattern of password]"));
  }

  /// <summary>
  /// Every parameter around a value counts, at any depth, but not the name of an appender. A pattern inside
  /// a connection string is treated as one: its server still shows.
  /// </summary>
  [Test]
  public void AParameterDeeperInsideAConnectionStringIsNotEchoed()
  {
    const string nested = "N3stedV4lue";
    string reported = Configure($"""
      <log4net>
        <appender name="TokenStore" type="log4net.Appender.AdoNetAppender">
          <param name="ConnectionString" type="log4net.Util.PatternString">
            <converter>
              <name value="{nested}" />
              <type value="log4net.Util.PatternStringConverters.NewLinePatternConverter" />
            </converter>
            <conversionPattern value="{ConnectionString}" />
            <param value="has no name" />
          </param>
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%message%newline" />
          </layout>
        </appender>
        <root>
          <appender-ref ref="TokenStore" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Setting Collection Property [AddConverter]"), "the converter was not added");
    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    Assert.That(reported, !Contains.Substring(nested).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain("db.example.invalid"));
    Assert.That(reported, Does.Contain("Cannot find Property [param of ConnectionString]"));
    // An appender is no parameter, whatever its name: its layout pattern still shows.
    Assert.That(reported, Does.Contain("Setting Property [ConversionPattern] to String value [%message%newline]"));
  }

  /// <summary>
  /// The nearest secret decides: a password is hidden whole, also inside a connection string.
  /// </summary>
  [Test]
  public void APasswordInsideAConnectionStringIsHiddenWhole()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="VaultAppender" type="{typeof(VaultAppender).AssemblyQualifiedName}">
          <connectionString>
            <password type="log4net.Util.PatternString">
              <conversionPattern value="user={Password}" />
            </password>
          </connectionString>
        </appender>
        <root>
          <appender-ref ref="VaultAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, Does.Contain("Setting Property [ConversionPattern] to String value [*****]"));
    Assert.That(reported, Does.Contain("Setting Property [Password] to object [*****]"));
    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
  }

  /// <summary>
  /// The error for a <c>${</c> without a closing brace names the type of the object, not what the object holds.
  /// </summary>
  [Test]
  public void AnUnclosedVariableReferenceDoesNotEchoTheObject()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="VaultAppender" type="{typeof(VaultAppender).AssemblyQualifiedName}">
          <connectionString>
            <password value="{Password}" />
            <entry value="{UnclosedPassword}" />
          </connectionString>
        </appender>
        <root>
          <appender-ref ref="VaultAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    Assert.That(reported, Does.Contain(
      "Cannot expand parameter [entry of connectionString] on object [log4net.Tests.Config.RedactTest+Vault]"));
  }

  /// <summary>
  /// Each message for a value inside a secret hides it, and names the type of the object, not what the object holds.
  /// </summary>
  [Test]
  public void AParameterInsideASecretThatCannotBeSetIsNotEchoed()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="VaultAppender" type="{typeof(VaultAppender).AssemblyQualifiedName}">
          <connectionString>
            <password value="{Password}" />
            <unknown value="{Password}" />
            <once value="{Password}" />
            <once value="{Password}" />
            <once type="log4net.Util.PatternString">
              <conversionPattern value="{Password}" />
            </once>
            <entry value="{Password}" />
            <entry type="log4net.Util.PatternString">
              <conversionPattern value="{Password}" />
            </entry>
            <inner value="{Password}" />
            <inner>
              <password value="{Password}" />
            </inner>
            <inner>
              <password value="{Password}" />
            </inner>
            <part>
              <password value="{Password}" />
            </part>
          </connectionString>
        </appender>
        <root>
          <appender-ref ref="VaultAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    const string vault = "object [log4net.Tests.Config.RedactTest+Vault]";
    Assert.That(reported, Does.Contain(
      "Cannot find Property [unknown of connectionString] to set object on [log4net.Tests.Config.RedactTest+Vault]"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [Once] on {vault}"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [entry of connectionString] on {vault}"));
    Assert.That(reported, Does.Contain($"Unable to set property [inner of connectionString] on {vault}"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [Inner] on {vault}"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [AddPart] on {vault}"));
    Assert.That(reported, Does.Contain("Setting Property [Once] to object [*****]"));
    Assert.That(reported, Does.Contain("Setting Collection Property [AddEntry] to object [*****]"));
  }

  /// <summary>
  /// An object whose parameter name is no secret can hold one. The messages name its type, not what it holds.
  /// </summary>
  [Test]
  public void AnObjectThatHoldsASecretIsNotEchoed()
  {
    string reported = Configure($"""
      <log4net>
        <appender name="VaultAppender" type="{typeof(VaultAppender).AssemblyQualifiedName}">
          <safe>
            <password value="{Password}" />
            <once type="log4net.Util.PatternString">
              <conversionPattern value="a shown text" />
            </once>
          </safe>
          <safe>
            <password value="{Password}" />
          </safe>
          <box>
            <password value="{Password}" />
          </box>
        </appender>
        <root>
          <appender-ref ref="VaultAppender" />
        </root>
      </log4net>
      """);

    Assert.That(reported, !Contains.Substring(Password).Using(StringComparison.Ordinal));
    const string vault = "[log4net.Tests.Config.RedactTest+Vault]";
    Assert.That(reported, Does.Contain($"Setting Property [Safe] to object {vault}"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [Safe] on object [{typeof(VaultAppender)}] using value {vault}"));
    Assert.That(reported, Does.Contain($"Setting Collection Property [AddBox] to object {vault}"));
    Assert.That(reported, Does.Contain($"Failed to set parameter [AddBox] on object [{typeof(VaultAppender)}] using value {vault}"));
    // A created string is no such object and still shows.
    Assert.That(reported, Does.Contain("Setting Property [Once] to object [a shown text]"));
  }

  /// <summary>Configures a repository from <paramref name="xml"/> and returns what log4net reported.</summary>
  private static string Configure(string xml)
  {
    List<LogLog> messages = [];
    bool internalDebugging = LogLog.InternalDebugging;
    try
    {
      LogLog.InternalDebugging = true;
      LogLog.ExecuteWithoutEmittingInternalMessages(() =>
      {
        using LogLog.LogReceivedAdapter _ = new(messages);
        XmlDocument document = new();
        document.LoadXml(xml);
        ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
        XmlConfigurator.Configure(repository, (XmlElement)document.DocumentElement!);
      });
    }
    finally
    {
      LogLog.InternalDebugging = internalDebugging;
    }

    return string.Join(Environment.NewLine, messages.ConvertAll(message => $"{message.Message}{Environment.NewLine}{message.Exception}"));
  }

  /// <summary>An object with a password of its own.</summary>
  private sealed class Vault
  {
    /// <summary>The password.</summary>
    public string? Password { get; set; }

    /// <summary>Can be set once.</summary>
    public string? Once
    {
      get;
      set => field = field is null ? value : throw new InvalidOperationException();
    }

    /// <summary>Can be set once. Has no conversion from a string.</summary>
    public Vault? Inner
    {
      get;
      set => field = field is null ? value : throw new InvalidOperationException();
    }

    /// <summary>Sets <see cref="Once"/>.</summary>
    public void AddEntry(string entry) => Once = entry;

    /// <summary>Sets <see cref="Inner"/>.</summary>
    public void AddPart(Vault part) => Inner = part;

    /// <summary>Shows the password, as the text of a record does.</summary>
    public override string ToString() => $"Vault {Password}";
  }

  /// <summary>Takes its connection string as an object.</summary>
  private sealed class VaultAppender : AppenderSkeleton
  {
    /// <summary>The object, named as a connection string.</summary>
    public Vault? ConnectionString { get; set; }

    /// <summary>An object whose name is no secret. Can be set once.</summary>
    public Vault? Safe
    {
      get;
      set => field = field is null ? value : throw new InvalidOperationException();
    }

    /// <summary>Sets <see cref="Safe"/>.</summary>
    public void AddBox(Vault box) => Safe = box;

    /// <inheritdoc/>
    protected override void Append(LoggingEvent loggingEvent)
    { }
  }
}
