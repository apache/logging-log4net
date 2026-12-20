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
using System.Globalization;
#if NET462_OR_GREATER
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
#endif
using System.Security;
using System.Security.Principal;
using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender;
using log4net.Util;
using NUnit.Framework;

using static log4net.Tests.TestThreads;

namespace log4net.Tests.Core;

[TestFixture]
public sealed class LoggingEventTest
{
  /// <summary>
  /// Without a repository the exception is rendered with its own <c>ToString()</c>, which may throw.
  /// </summary>
  [Test]
  public void ExceptionStringWithoutRepositoryFallsBackWhenTheExceptionCannotRender()
    => Assert.That(new LoggingEvent(null, null, "logger", Level.Error, "message", new Util.UnrenderableException())
      .GetExceptionString(),
      Is.EqualTo("log4net.Tests.Util.UnrenderableException: <Exception while rendering exception: System.InvalidOperationException>"));

  // net8 deprecates BinaryFormatter used in testing.
#if NET462_OR_GREATER
  private static readonly DateTime _localTime
    = new(2000, 7, 1, 0, 0, 0, 0, CultureInfo.InvariantCulture.Calendar, DateTimeKind.Local);

  [Test]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2300:Do not use insecure deserializer BinaryFormatter")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2301:Do not use insecure deserializer BinaryFormatter")]
  public void SerializeDeserialize_BinaryFormatter()
  {
    DateTime timestamp = _localTime.ToUniversalTime();
    LoggingEvent ev = new(new()
    {
      LoggerName = "aLogger",
      Level = Level.Log4Net_Debug,
      Message = "aMessage",
      ThreadName = "aThread",
      TimeStampUtc = timestamp,
      LocationInfo = new LocationInfo(GetType()),
      UserName = "aUser",
      Identity = "anIdentity",
      ExceptionString = "anException",
      Domain = "aDomain",
      Properties = new PropertiesDictionary { ["foo"] = "bar" },
    });

    BinaryFormatter formatter = new();
    using MemoryStream stream = new();
    formatter.Serialize(stream, ev);
    stream.Position = 0;
    LoggingEvent ev2 = (LoggingEvent)formatter.Deserialize(stream);

    Assert.That(ev2.LoggerName, Is.EqualTo("aLogger"));
    Assert.That(ev2.Level, Is.EqualTo(Level.Log4Net_Debug));
    Assert.That(ev2.MessageObject, Is.Null);
    Assert.That(ev2.RenderedMessage, Is.EqualTo("aMessage"));
    Assert.That(ev2.ThreadName, Is.EqualTo("aThread"));
    Assert.That(ev2.TimeStampUtc, Is.EqualTo(timestamp));
    Assert.That(ev2.LocationInfo, Is.Not.Null);
    Assert.That(ev2.LocationInfo.ClassName, Is.EqualTo("System.RuntimeMethodHandle"));
    Assert.That(ev2.LocationInfo.MethodName, Is.EqualTo("InvokeMethod"));
    Assert.That(ev2.LocationInfo.FileName, Is.Null);
    Assert.That(ev2.LocationInfo.LineNumber, Is.EqualTo("0"));
    Assert.That(ev2.UserName, Is.EqualTo("aUser"));
    Assert.That(ev2.Identity, Is.EqualTo("anIdentity"));
    Assert.That(ev2.ExceptionObject, Is.Null);
    Assert.That(ev2.GetExceptionString(), Is.EqualTo("anException"));
    Assert.That(ev2.Domain, Is.EqualTo("aDomain"));
    Assert.That(ev.Properties, Has.Count.EqualTo(1));
    Assert.That(ev2.Properties["foo"], Is.EqualTo("bar"));
  }

  /// <summary>
  /// Loads and validates the cached serialized v2 event data from the log4net2-SerializeEvent directory.
  /// </summary>
  [Test]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2300:Do not use insecure deserializer BinaryFormatter")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2301:Do not use insecure deserializer BinaryFormatter")]
  public void DeserializeV2()
  {
    const string datPath = @"..\..\..\..\integration-testing\log4net2-SerializeEvent\SerializeV2Event.dat";
    using Stream stream = File.OpenRead(datPath);
    BinaryFormatter formatter = new();
    LoggingEvent ev = (LoggingEvent)formatter.Deserialize(stream);
    Assert.That(ev, Is.Not.Null);

    Assert.That(ev.LoggerName, Is.EqualTo("aLogger"));
    Assert.That(ev.Level, Is.EqualTo(Level.Log4Net_Debug));
    Assert.That(ev.MessageObject, Is.Null);
    Assert.That(ev.RenderedMessage, Is.EqualTo("aMessage"));
    Assert.That(ev.ThreadName, Is.EqualTo("aThread"));
    Assert.That(ev.LocationInfo, Is.Not.Null);
    Assert.That(ev.LocationInfo.ClassName, Is.EqualTo("?"));
    Assert.That(ev.LocationInfo.MethodName, Is.EqualTo("?"));
    Assert.That(ev.LocationInfo.FileName, Is.EqualTo("?"));
    Assert.That(ev.LocationInfo.LineNumber, Is.EqualTo("?"));
    Assert.That(ev.UserName, Is.EqualTo("aUser"));
    Assert.That(ev.Identity, Is.EqualTo("anIdentity"));
    Assert.That(ev.ExceptionObject, Is.Null);
    Assert.That(ev.GetExceptionString(), Is.EqualTo("anException"));
    Assert.That(ev.Domain, Is.EqualTo("aDomain"));
    Assert.That(ev.Properties, Has.Count.EqualTo(1));
    Assert.That(ev.Properties["foo"], Is.EqualTo("bar"));
    Assert.That(ev.TimeStampUtc, Is.EqualTo(_localTime.ToUniversalTime()));
  }
#endif // NET462_OR_GREATER

  /// <summary>
  /// Tests <c>LoggingEvent.ReviseThreadName</c>, which is not publicly visible.
  /// </summary>
  [Test]
  public void ReviseThreadNameTest()
  {
    Assert.That(ReviseThreadName("PoolBoy"), Is.EqualTo("PoolBoy"));
    AssertIsCurrentThreadId(ReviseThreadName(null));
    AssertIsCurrentThreadId(ReviseThreadName(string.Empty));
    AssertIsCurrentThreadId(ReviseThreadName(".NET ThreadPool Worker"));
    AssertIsCurrentThreadId(ReviseThreadName(".NET TP Worker"));
    AssertIsCurrentThreadId(ReviseThreadName(".NET Long Running Task"));

    static string ReviseThreadName(string? name)
    {
      return typeof(LoggingEvent).Invoke<string>(nameof(ReviseThreadName), [name]);
    }

    static void AssertIsCurrentThreadId(string name)
      => Assert.That(SystemInfo.CurrentThreadId.ToString(CultureInfo.InvariantCulture), Is.EqualTo(name));
  }

  /// <summary>
  /// A principal whose name cannot be read costs the identity, not the event.
  /// </summary>
  [TestCaseSource(nameof(UnreadableNameExceptions))]
  public void AnUnreadableNameGivesAnEmptyIdentity(Exception thrown)
    => Assert.That(IdentityAs(new TestPrincipal(() => throw thrown)), Is.Empty);

  /// <summary>
  /// The exception that cost the identity is in the internal debug output.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void AnUnreadableNameIsInTheInternalDebugOutput()
  {
    InvalidOperationException thrown = new("The principal cannot be read.");
    List<LogLog> messages = [];
    bool wasDebugging = LogLog.InternalDebugging;
    LogLog.InternalDebugging = true;
    try
    {
      using LogLog.LogReceivedAdapter adapter = new(messages);
      _ = IdentityAs(new TestPrincipal(() => throw thrown));
    }
    finally
    {
      LogLog.InternalDebugging = wasDebugging;
    }

    Assert.That(messages.ConvertAll(m => m.Exception), Does.Contain(thrown));
  }

  /// <summary>
  /// Without internal debugging an unreadable name reports nothing, so no line for each event.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void AnUnreadableNameReportsNothingWithoutInternalDebugging()
  {
    List<LogLog> messages = [];
    bool wasDebugging = LogLog.InternalDebugging;
    LogLog.InternalDebugging = false;
    try
    {
      using LogLog.LogReceivedAdapter adapter = new(messages);
      _ = IdentityAs(new TestPrincipal(() => throw new InvalidOperationException("The principal cannot be read.")));
    }
    finally
    {
      LogLog.InternalDebugging = wasDebugging;
    }

    Assert.That(
      messages.FindAll(m => m.Message.StartsWith("Exception while trying to get current thread principal", StringComparison.Ordinal)),
      Is.Empty);
  }

  /// <summary>
  /// Pin, passes without the fix too: the two exceptions caught before still give an empty identity.
  /// </summary>
  [TestCaseSource(nameof(ExceptionsCaughtBefore))]
  public void TheExceptionsCaughtBeforeStillGiveAnEmptyIdentity(Exception thrown)
    => Assert.That(IdentityAs(new TestPrincipal(() => throw thrown)), Is.Empty);

  /// <summary>
  /// Pin, passes without the fix too: a missing principal, identity or name gives an empty identity.
  /// </summary>
  [TestCaseSource(nameof(PrincipalsWithoutAName))]
  public void AMissingPrincipalIdentityOrNameGivesAnEmptyIdentity(IPrincipal? principal)
    => Assert.That(IdentityAs(principal), Is.Empty);

  /// <summary>
  /// Pin, passes without the fix too: a fatal exception still leaves the getter.
  /// </summary>
  [Test]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2201:Do not raise reserved exception types")]
  public void AFatalExceptionLeavesTheIdentityGetter()
  {
    Exception? caught = null;

    RunAs("Reader", new TestPrincipal(() => throw new OutOfMemoryException()), () =>
    {
      try
      {
        _ = CreateEvent().Identity;
      }
      catch (OutOfMemoryException e)
      {
        caught = e;
      }
    });

    Assert.That(caught, Is.Not.Null);
  }

  /// <summary>
  /// The Windows principal policy off Windows makes <c>Thread.CurrentPrincipal</c> itself throw.
  /// </summary>
  [Test]
  [NonParallelizable]
  [Platform(Exclude = "Win")]
  public void TheWindowsPrincipalPolicyOffWindowsGivesAnEmptyIdentity()
  {
    string? identity = "unset";
    AppDomain.CurrentDomain.SetPrincipalPolicy(PrincipalPolicy.WindowsPrincipal);
    try
    {
      // No principal on the thread, so the getter asks the policy.
      identity = IdentityAs(null);
    }
    finally
    {
      // The default of .NET on Linux and macOS
      AppDomain.CurrentDomain.SetPrincipalPolicy(PrincipalPolicy.NoPrincipal);
    }

    Assert.That(identity, Is.Empty);
  }

  /// <summary>
  /// <c>%identity</c> writes an empty identity and the rest of the event when the principal cannot be read.
  /// </summary>
  [Test]
  public void ThePatternLayoutWritesTheEventOfAnUnreadablePrincipal()
    => Assert.That(LogWithUnreadablePrincipal(new PatternLayout("%level [%identity] %message|"), isBuffered: false),
      Is.EqualTo("INFO [] hello|"));

  /// <summary>
  /// <see cref="XmlLayout"/> writes the whole event when the principal cannot be read.
  /// </summary>
  [Test]
  public void XmlLayoutWritesTheEventOfAnUnreadablePrincipal()
    => Assert.That(LogWithUnreadablePrincipal(Activated(new XmlLayout()), isBuffered: false),
      Does.Contain("<log4net:message>hello</log4net:message>"));

  /// <summary>
  /// <see cref="XmlLayoutSchemaLog4J"/> writes the event when the principal cannot be read.
  /// </summary>
  [Test]
  public void XmlLayoutSchemaLog4JWritesTheEventOfAnUnreadablePrincipal()
    => Assert.That(LogWithUnreadablePrincipal(Activated(new XmlLayoutSchemaLog4J()), isBuffered: false),
      Does.Contain("<log4j:message>hello</log4j:message>"));

  /// <summary>
  /// A buffer with the default fix, which reads the identity, keeps the event of an unreadable principal.
  /// </summary>
  [Test]
  public void ABufferWithTheDefaultFixKeepsTheEventOfAnUnreadablePrincipal()
    => Assert.That(LogWithUnreadablePrincipal(new PatternLayout("%message|"), isBuffered: true),
      Is.EqualTo("hello|"));

  [Test]
  public void UserNameTest()
  {
    string expectedUserName = Environment.OSVersion.Platform == PlatformID.Win32NT
      ? @$"{Environment.UserDomainName}\{Environment.UserName}"
      : Environment.UserName;
    LoggingEvent sut = new();
    Assert.That(sut.UserName, Is.EqualTo(expectedUserName));
  }

  /// <summary>
  /// Exceptions that the getter did not catch before.
  /// </summary>
  private static IEnumerable<TestCaseData> UnreadableNameExceptions()
    => [Named(new InvalidOperationException("The principal cannot be read.")), Named(new PlatformNotSupportedException())];

  /// <summary>
  /// Exceptions that the getter caught before.
  /// </summary>
  private static IEnumerable<TestCaseData> ExceptionsCaughtBefore()
    => [Named(new ObjectDisposedException("identity")), Named(new SecurityException())];

  /// <summary>
  /// A test case named after the type of <paramref name="thrown"/>, whose message may hold a newline.
  /// </summary>
  private static TestCaseData Named(Exception thrown) => new TestCaseData(thrown).SetName($"{{m}}({thrown.GetType().Name})");

  /// <summary>
  /// No principal, a principal without an identity, and an identity without a name.
  /// </summary>
  private static IEnumerable<TestCaseData> PrincipalsWithoutAName()
    => [
      new TestCaseData(new object?[] { null }).SetName("{m}(no principal)"),
      new TestCaseData(new TestPrincipal((IIdentity?)null)).SetName("{m}(no identity)"),
      new TestCaseData(new TestPrincipal(() => null)).SetName("{m}(no name)"),
    ];

  /// <summary>
  /// Creates an event without a repository.
  /// </summary>
  private static LoggingEvent CreateEvent()
    => new(typeof(LoggingEventTest), null, "Audit", Level.Info, "hello", null);

  /// <summary>
  /// Reads the identity of a new event on a thread whose principal is <paramref name="principal"/>.
  /// </summary>
  private static string? IdentityAs(IPrincipal? principal)
  {
    string? identity = "unset";
    RunAs("Reader", principal,
      () => LogLog.ExecuteWithoutEmittingInternalMessages(() => identity = CreateEvent().Identity));
    return identity;
  }

  /// <summary>
  /// Logs "hello" on a thread whose principal cannot be read, to <paramref name="layout"/>, behind a
  /// buffer with the default fix when <paramref name="isBuffered"/>.
  /// </summary>
  private static string LogWithUnreadablePrincipal(ILayout layout, bool isBuffered)
  {
    StringAppender target = new() { Layout = layout };
    IAppender appender = target;
    if (isBuffered)
    {
      BufferingForwardingAppender buffer = new();
      buffer.AddAppender(target);
      buffer.ActivateOptions();
      appender = buffer;
    }
    Repository.Hierarchy.Hierarchy hierarchy = (Repository.Hierarchy.Hierarchy)LogManager.CreateRepository(Guid.NewGuid().ToString());
    hierarchy.Root.AddAppender(appender);
    hierarchy.Configured = true;
    ILogger logger = hierarchy.GetLogger("Audit");

    RunAs("Reader", new TestPrincipal(() => throw new InvalidOperationException("The principal cannot be read.")),
      () => LogLog.ExecuteWithoutEmittingInternalMessages(
        () => logger.Log(typeof(LoggingEventTest), Level.Info, "hello", null)));
    hierarchy.Shutdown();

    return target.GetString();
  }

  /// <summary>
  /// Activates <paramref name="layout"/>.
  /// </summary>
  private static T Activated<T>(T layout) where T : XmlLayoutBase
  {
    layout.ActivateOptions();
    return layout;
  }
}