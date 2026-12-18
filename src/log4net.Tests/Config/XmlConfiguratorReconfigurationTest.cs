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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;

using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Repository;
using log4net.Repository.Hierarchy;
using log4net.Util;

using NUnit.Framework;

using PeanutButter.Utils;

namespace log4net.Tests.Config;

/// <summary>
/// Reconfiguring must not leave two <see cref="FileAppender"/> instances holding one file.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class XmlConfiguratorReconfigurationTest
{
  /// <summary>
  /// Records every open and close call, so a test can assert their order.
  /// </summary>
  /// <remarks>Public because the configurator instantiates it by name.</remarks>
  public sealed class RecordingLock : FileAppender.LockingModelBase
  {
    /// <summary>Open and close calls across all instances, in order.</summary>
    internal static List<string> Calls { get; } = [];

    private string _tag = "?";

    /// <inheritdoc/>
    public override void ActivateOptions()
    { }

    /// <inheritdoc/>
    public override void OpenFile(string filename, bool append, Encoding encoding)
    {
      _tag = CurrentAppender?.Name ?? "?";
      Calls.Add($"open {_tag}");
    }

    /// <inheritdoc/>
    public override void CloseFile() => Calls.Add($"close {_tag}");

    /// <inheritdoc/>
    public override Stream? AcquireLock() => Stream.Null;

    /// <inheritdoc/>
    public override void ReleaseLock()
    { }

    /// <inheritdoc/>
    public override void OnClose()
    { }
  }

  /// <summary>Fails to activate, the way an appender does when a required option is missing.</summary>
  /// <remarks>Public because the configurator instantiates it by name.</remarks>
  public sealed class ThrowingAppender : AppenderSkeleton
  {
    /// <summary>Whether the configurator closed the appender it could not activate.</summary>
    internal static bool Closed { get; private set; }

    /// <summary>Clears the static state this appender records.</summary>
    internal static void Reset() => Closed = false;

    /// <inheritdoc/>
    public override void ActivateOptions() => throw new InvalidOperationException("no RemoteAddress");

    /// <inheritdoc/>
    protected override void OnClose() => Closed = true;

    /// <inheritdoc/>
    protected override void Append(LoggingEvent loggingEvent)
    { }
  }

  /// <summary>Fails to activate while holding an appender that a logger also holds directly.</summary>
  /// <remarks>Public because the configurator instantiates it by name.</remarks>
  public sealed class ThrowingForwarder : ForwardingAppender
  {
    /// <inheritdoc/>
    public override void ActivateOptions() => throw new InvalidOperationException("no target");
  }

  /// <summary>Records what its instances receive, and what they receive before their activation.</summary>
  /// <remarks>Public because the configurator instantiates it by name.</remarks>
  public sealed class Sink : AppenderSkeleton
  {
    internal static ConcurrentQueue<string> Received { get; } = new();

    internal static ConcurrentQueue<string> ReceivedBeforeActivation { get; } = new();

    /// <summary>Runs inside the next activation.</summary>
    internal static Action? Activating { get; set; }

    /// <summary>Runs inside each append.</summary>
    internal static Action? Appending { get; set; }

    private bool _isActivated;

    /// <summary>Clears the static state this appender records.</summary>
    internal static void Reset()
    {
      while (Received.TryDequeue(out _))
      { }
      while (ReceivedBeforeActivation.TryDequeue(out _))
      { }
      Activating = null;
      Appending = null;
    }

    /// <inheritdoc/>
    public override void ActivateOptions()
    {
      Activating?.Invoke();
      _isActivated = true;
    }

    /// <inheritdoc/>
    protected override void Append(LoggingEvent loggingEvent)
    {
      Appending?.Invoke();
      (_isActivated ? Received : ReceivedBeforeActivation).Enqueue(loggingEvent.EnsureNotNull().RenderedMessage!);
    }
  }

  /// <summary>Logs through its repository while the configurator sets its option.</summary>
  /// <remarks>Public because the configurator instantiates it by name.</remarks>
  public sealed class LogsWhileParsed : AppenderSkeleton
  {
    internal static ILoggerRepository? Repository { get; set; }

    /// <summary>The message. The configurator is at this appender when it arrives, so at a later logger than root.</summary>
    public string Message
    {
      get;
      set
      {
        field = value;
        Log(Repository!, "Requests", value);
      }
    } = string.Empty;

    /// <inheritdoc/>
    protected override void Append(LoggingEvent loggingEvent)
    { }
  }

  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

  private ILoggerRepository? _repository;

  /// <summary>The configurator's time for a long write, while a test has changed it.</summary>
  private int? _longWriteMillis;

  /// <summary>The call log is static, so it carries over between the tests in this fixture.</summary>
  [SetUp]
  public void SetUp()
  {
    RecordingLock.Calls.Clear();
    ThrowingAppender.Reset();
    Sink.Reset();
  }

  /// <summary>Closes the appenders, in case the test left the repository running.</summary>
  [TearDown]
  public void TearDown()
  {
    if (_longWriteMillis is int original)
    {
      typeof(XmlHierarchyConfigurator).SetFieldValue("_longWriteMillis", original);
      _longWriteMillis = null;
    }
    if (_repository is not null)
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(_repository.Shutdown);
      _repository = null;
    }
  }

  /// <summary>
  /// Configuring the live repository again is what the file watcher does on every change. The
  /// incoming appender used to open the file while the outgoing one still held it.
  /// </summary>
  [Test]
  public void ReconfiguringClosesTheOutgoingAppenderBeforeOpeningTheNewOne()
  {
    using AutoTempFolder folder = new();
    FileInfo configFile = new(Path.Combine(folder.Path, "log.config"));
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      Write(configFile, folder, "first");
      XmlConfigurator.Configure(_repository, configFile);

      Write(configFile, folder, "second");
      XmlConfigurator.Configure(_repository, configFile);

      _repository.Shutdown();
      _repository = null;
    });

    Assert.That(RecordingLock.Calls,
      Is.EqualTo(new[] { "open first", "close first", "open second", "close second" }));
  }

  /// <summary>
  /// Activation runs after the logger has taken the appender, so a failure has to be caught and
  /// the appender taken back off the logger rather than escaping the configuration pass.
  /// </summary>
  [Test]
  public void AnAppenderThatCannotActivateIsDetachedAndClosed()
  {
    using AutoTempFolder folder = new();
    FileInfo configFile = new(Path.Combine(folder.Path, "log.config"));
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      WriteThrowing(configFile);
      XmlConfigurator.Configure(_repository, configFile);
    });

    Assert.That(ThrowingAppender.Closed, Is.True);
    Assert.That(_repository.GetAppenders(), Is.Empty);
  }

  /// <summary>
  /// The appenders are activated in one loop, so a failure in it must not cost the appenders
  /// behind it their activation.
  /// </summary>
  [Test]
  public void AFailedActivationDoesNotStopTheOnesBehindIt()
  {
    using AutoTempFolder folder = new();
    FileInfo configFile = new(Path.Combine(folder.Path, "log.config"));
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      WriteThrowingThenWorking(configFile, folder);
      XmlConfigurator.Configure(_repository, configFile);
    });

    Assert.That(RecordingLock.Calls, Is.EqualTo(new[] { "open working" }));
    Assert.That(_repository.GetAppenders().Select(a => a.Name), Is.EqualTo(new[] { "working" }));
  }

  /// <summary>
  /// Closing a container closes what it holds, so discarding one that failed to activate must not
  /// take down an appender a logger still holds directly.
  /// </summary>
  [Test]
  public void DiscardingAContainerLeavesItsChildrenOpen()
  {
    using AutoTempFolder folder = new();
    FileInfo configFile = new(Path.Combine(folder.Path, "log.config"));
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      WriteThrowingForwarder(configFile, folder);
      XmlConfigurator.Configure(_repository, configFile);
    });

    Assert.That(RecordingLock.Calls, Is.EqualTo(new[] { "open working" }));
    Assert.That(_repository.GetAppenders().Select(a => a.Name), Is.EqualTo(new[] { "working" }));
  }

  /// <summary>
  /// A logger held its new appender while the configurator was still at a later logger, so an event
  /// reached an appender that was not activated.
  /// </summary>
  [Test]
  public void AnEventLoggedWhileTheConfiguratorParsesGoesToTheOldAppender()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    LogsWhileParsed.Repository = _repository;
    XmlElement config = Parse($"""
      <log4net>
        <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
        <appender name="Later" type="{typeof(LogsWhileParsed).AssemblyQualifiedName}">
          <message value="logged while the configurator was at a later logger" />
        </appender>
        <root>
          <level value="INFO" />
          <appender-ref ref="File" />
        </root>
        <logger name="Other" additivity="false">
          <appender-ref ref="Later" />
        </logger>
      </log4net>
      """);

    XmlConfigurator.Configure(_repository, config);
    Assert.That(Sink.Received, Is.Empty, "root has no appender yet");
    XmlConfigurator.Configure(_repository, config);

    Assert.That(Sink.ReceivedBeforeActivation, Is.Empty);
    Assert.That(Sink.Received, Is.EqualTo(new[] { "logged while the configurator was at a later logger" }));
  }

  /// <summary>A logging call waits until the new appender is active, and no event is lost.</summary>
  [Test]
  public void AnEventLoggedDuringTheSwapGoesToTheNewAppender()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlElement config = Parse($"""
      <log4net>
        <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
        <root>
          <level value="INFO" />
          <appender-ref ref="File" />
        </root>
      </log4net>
      """);
    XmlConfigurator.Configure(_repository, config);

    ReaderWriterLockSlim rootLock = AppenderLock(((Repository.Hierarchy.Hierarchy)_repository).Root);
    Thread request = new(() => Log(_repository, "Requests", "logged during the swap")) { IsBackground = true };
    Sink.Activating = () =>
    {
      request.Start();
      SpinWait.SpinUntil(() => rootLock.WaitingReadCount > 0 || !request.IsAlive, _timeout);
    };
    XmlConfigurator.Configure(_repository, config);

    Assert.That(request.Join(_timeout), Is.True);
    Assert.That(Sink.ReceivedBeforeActivation, Is.Empty);
    Assert.That(Sink.Received, Is.EqualTo(new[] { "logged during the swap" }));
  }

  /// <summary>
  /// A reload adds a logger that is not additive. Until it has its appenders, its events go where they went before.
  /// </summary>
  [Test]
  public void AnEventOfANewLoggerIsNotLostWhileTheReloadRuns()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    string root = $"""
      <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
      <appender name="AuditFile" type="{typeof(Sink).AssemblyQualifiedName}" />
      <root>
        <level value="INFO" />
        <appender-ref ref="File" />
      </root>
      """;
    XmlConfigurator.Configure(_repository, Parse($"<log4net>{root}</log4net>"));

    ReaderWriterLockSlim rootLock = AppenderLock(((Repository.Hierarchy.Hierarchy)_repository).Root);
    Thread request = new(() => Log(_repository, "Audit", "role admin granted to alice")) { IsBackground = true };
    Sink.Activating = () =>
    {
      Sink.Activating = null;
      request.Start();
      SpinWait.SpinUntil(() => rootLock.WaitingReadCount > 0 || !request.IsAlive, _timeout);
    };
    XmlConfigurator.Configure(_repository, Parse($"""
      <log4net>{root}<logger name="Audit" additivity="false"><appender-ref ref="AuditFile" /></logger></log4net>
      """));

    Assert.That(request.Join(_timeout), Is.True);
    Assert.That(Sink.Received, Is.EqualTo(new[] { "role admin granted to alice" }));
    Assert.That(((Logger)_repository.GetLogger("Audit")).Additivity, Is.False);
  }

  /// <summary>
  /// The configurator gave a new logger its additivity before it read the appenders of that logger:
  /// meanwhile the logger had no appender and no parent.
  /// </summary>
  [Test]
  public void AnEventOfANewLoggerIsNotLostWhileTheConfiguratorReadsItsAppenders()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    LogsWhileParsed.Repository = _repository;
    string root = $"""
      <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
      <root>
        <level value="INFO" />
        <appender-ref ref="File" />
      </root>
      """;
    XmlConfigurator.Configure(_repository, Parse($"<log4net>{root}</log4net>"));

    XmlConfigurator.Configure(_repository, Parse($"""
      <log4net>{root}
        <appender name="AuditFile" type="{typeof(LogsWhileParsed).AssemblyQualifiedName}">
          <message value="role admin granted to alice" />
        </appender>
        <logger name="Requests" additivity="false">
          <appender-ref ref="AuditFile" />
        </logger>
      </log4net>
      """));

    Assert.That(Sink.Received, Is.EqualTo(new[] { "role admin granted to alice" }));
    Assert.That(((Logger)_repository.GetLogger("Requests")).Additivity, Is.False);
  }

  /// <summary>An additivity child element still wins over the attribute.</summary>
  [TestCase("true", "false", false)]
  [TestCase("false", "true", true)]
  public void AnAdditivityChildElementWinsOverTheAttribute(string attribute, string child, bool expected)
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlElement config = Parse($"""
      <log4net><logger name="Audit" additivity="{attribute}"><additivity value="{child}" /></logger></log4net>
      """);

    XmlConfigurator.Configure(_repository, config);
    XmlConfigurator.Configure(_repository, config);

    Assert.That(((Logger)_repository.GetLogger("Audit")).Additivity, Is.EqualTo(expected));
  }

  /// <summary>
  /// A reload waited for a logger whose appender was still writing, with the loggers before it locked.
  /// </summary>
  [Test]
  public void AReloadWaitsForABusyLoggerWithoutStoppingTheOthers()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new();
    XmlElement config = Parse($"""
      <log4net>
        <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
        <appender name="Smtp" type="{typeof(Sink).AssemblyQualifiedName}" />
        <logger name="Audit" additivity="false"><appender-ref ref="File" /></logger>
        <logger name="Mail" additivity="false"><appender-ref ref="Smtp" /></logger>
      </log4net>
      """);
    XmlConfigurator.Configure(hierarchy, config);
    // The swap does not wait in its look, so a thread that waits for the lock of a logger is in the swap itself.
    SetLongWriteMillis(0);
    ReaderWriterLockSlim auditLock = AppenderLock(hierarchy.GetLogger("Audit"));
    ReaderWriterLockSlim mailLock = AppenderLock(hierarchy.GetLogger("Mail"));
    using ManualResetEventSlim sending = new();
    using ManualResetEventSlim release = new();
    Sink.Appending = () =>
    {
      Sink.Appending = null;
      sending.Set();
      release.Wait(_timeout);
    };
    Thread mail = new(() => Log(hierarchy, "Mail", "mail")) { IsBackground = true };
    mail.Start();
    Assert.That(sending.Wait(_timeout), Is.True);

    Thread reload = new(() => XmlConfigurator.Configure(hierarchy, config)) { IsBackground = true };
    reload.Start();
    SpinWait.SpinUntil(() => mailLock.WaitingWriteCount > 0 || !reload.IsAlive, _timeout);
    bool isAuditFree = auditLock.TryEnterReadLock(0);
    if (isAuditFree)
    {
      auditLock.ExitReadLock();
    }
    release.Set();

    Assert.That(isAuditFree, Is.True, "the reload holds the lock of Audit while it waits for Mail");
    Assert.That(mail.Join(_timeout), Is.True);
    Assert.That(reload.Join(_timeout), Is.True);
  }

  /// <summary>
  /// A write that ends at once is no long write: its logger is not stopped while the reload waits for the long write of another one.
  /// </summary>
  [Test]
  public void AReloadDoesNotStopALoggerWithAShortWriteWhileItWaitsForALongOne()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new();
    XmlElement config = Parse($"""
      <log4net>
        <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
        <appender name="Smtp" type="{typeof(Sink).AssemblyQualifiedName}" />
        <logger name="Audit" additivity="false"><appender-ref ref="File" /></logger>
        <logger name="Mail" additivity="false"><appender-ref ref="Smtp" /></logger>
        <logger name="Last" additivity="false"><appender-ref ref="File" /></logger>
      </log4net>
      """);
    XmlConfigurator.Configure(hierarchy, config);
    // Long enough for this thread to end its writes, also on a busy machine.
    SetLongWriteMillis(1000);
    ReaderWriterLockSlim auditLock = AppenderLock(hierarchy.GetLogger("Audit"));
    ReaderWriterLockSlim mailLock = AppenderLock(hierarchy.GetLogger("Mail"));
    ReaderWriterLockSlim lastLock = AppenderLock(hierarchy.GetLogger("Last"));
    using ManualResetEventSlim sending = new();
    using ManualResetEventSlim release = new();
    Sink.Appending = () =>
    {
      Sink.Appending = null;
      sending.Set();
      release.Wait(_timeout);
    };
    Thread mail = new(() => Log(hierarchy, "Mail", "mail")) { IsBackground = true };
    mail.Start();
    Assert.That(sending.Wait(_timeout), Is.True);

    // Writes on Audit and on Last are running when the reload comes to them, and end then.
    auditLock.EnterReadLock();
    lastLock.EnterReadLock();
    Thread reload = new(() => XmlConfigurator.Configure(hierarchy, config)) { IsBackground = true };
    reload.Start();
    SpinWait.SpinUntil(() => auditLock.WaitingWriteCount > 0 || !reload.IsAlive, _timeout);
    auditLock.ExitReadLock();
    // The reload looks at Last after Mail: from here on a thread that waits for Mail is the swap itself.
    bool hasLookedAtAll = SpinWait.SpinUntil(() => lastLock.WaitingWriteCount > 0, TimeSpan.FromSeconds(5));
    lastLock.ExitReadLock();
    SpinWait.SpinUntil(() => mailLock.WaitingWriteCount > 0 || !reload.IsAlive, _timeout);
    bool isAuditFree = auditLock.TryEnterReadLock(0);
    if (isAuditFree)
    {
      auditLock.ExitReadLock();
    }
    release.Set();

    Assert.That(_longWriteMillis, Is.EqualTo(50));
    Assert.That(hasLookedAtAll, Is.True, "the reload waits for Mail before it has looked at all loggers");
    Assert.That(isAuditFree, Is.True, "the reload holds the lock of Audit while it waits for Mail");
    Assert.That(mail.Join(_timeout), Is.True);
    Assert.That(reload.Join(_timeout), Is.True);
  }

  /// <summary>One configurator can read two documents: the second pass does not swap the loggers of the first again.</summary>
  [Test]
  public void ASecondDocumentLeavesTheLoggersOfTheFirstOneAlone()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    string sink = typeof(Sink).AssemblyQualifiedName!;
    XmlHierarchyConfigurator configurator = new(hierarchy);
    configurator.Configure(Parse($"""
      <log4net><appender name="File" type="{sink}" /><root><level value="INFO" /><appender-ref ref="File" /></root></log4net>
      """));
    configurator.Configure(Parse($"""
      <log4net><appender name="Other" type="{sink}" /><logger name="Audit"><appender-ref ref="Other" /></logger></log4net>
      """));

    LogLog.ExecuteWithoutEmittingInternalMessages(() => Log(hierarchy, "Requests", "event"));

    Assert.That(Sink.Received, Is.EqualTo(new[] { "event" }));
  }

  /// <summary>Two buffers share their target: the first logger that swapped closed it for the other one.</summary>
  [Test]
  public void AReloadWritesEveryBufferBeforeItClosesTheSharedTarget()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlElement config = Parse($"""
      <log4net>
        <appender name="File" type="{typeof(Sink).AssemblyQualifiedName}" />
        <appender name="AuditBuffer" type="log4net.Appender.BufferingForwardingAppender">
          <bufferSize value="100" />
          <appender-ref ref="File" />
        </appender>
        <appender name="BillingBuffer" type="log4net.Appender.BufferingForwardingAppender">
          <bufferSize value="100" />
          <appender-ref ref="File" />
        </appender>
        <root>
          <level value="INFO" />
          <appender-ref ref="File" />
        </root>
        <logger name="Audit" additivity="false">
          <appender-ref ref="AuditBuffer" />
        </logger>
        <logger name="Billing" additivity="false">
          <appender-ref ref="BillingBuffer" />
        </logger>
      </log4net>
      """);

    XmlConfigurator.Configure(_repository, config);
    Log(_repository, "Audit", "role admin granted to alice");
    Log(_repository, "Billing", "invoice 17 sent");
    LogLog.ExecuteWithoutEmittingInternalMessages(() => XmlConfigurator.Configure(_repository, config));

    Assert.That(Sink.Received, Is.EquivalentTo(new[] { "role admin granted to alice", "invoice 17 sent" }));
  }

  /// <summary>A logger that a configuration names twice takes the appenders of its last element.</summary>
  [Test]
  public void ALoggerNamedTwiceTakesItsLastAppenders()
  {
    _repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    XmlConfigurator.Configure(_repository, Parse($"""
      <log4net>
        <appender name="Earlier" type="{typeof(Sink).AssemblyQualifiedName}" />
        <appender name="Later" type="{typeof(Sink).AssemblyQualifiedName}" />
        <root><appender-ref ref="Earlier" /></root>
        <root><appender-ref ref="Later" /></root>
      </log4net>
      """));

    Assert.That(_repository.GetAppenders().Select(appender => appender.Name), Is.EqualTo(new[] { "Later" }));
  }

  /// <summary>
  /// One reload swaps at a time. Two that lock the same loggers in a different order would wait for each other forever.
  /// </summary>
  [Test]
  public void TwoReloadsAtOnceDoNotWaitForEachOther()
  {
    // Not registered with LogManager: if the reloads wait for each other, the exit of the process must not.
    Repository.Hierarchy.Hierarchy hierarchy = new();
    ReaderWriterLockSlim first = AppenderLock(hierarchy.GetLogger("First"));
    ReaderWriterLockSlim second = AppenderLock(hierarchy.GetLogger("Second"));
    // Both loggers are still writing, so each reload begins with the logger that its file names first. It does not wait in its look.
    SetLongWriteMillis(0);
    first.EnterReadLock();
    second.EnterReadLock();

    Thread backwards = StartReload("""<log4net><logger name="Second" /><logger name="First" /></log4net>""");
    SpinWait.SpinUntil(() => second.WaitingWriteCount == 1, _timeout);
    Thread forwards = StartReload("""<log4net><logger name="First" /><logger name="Second" /></log4net>""");
    SpinWait.SpinUntil(() => forwards.ThreadState.HasFlag(ThreadState.WaitSleepJoin), _timeout);
    int waitingForFirst = first.WaitingWriteCount;
    first.ExitReadLock();
    second.ExitReadLock();

    Assert.That(waitingForFirst, Is.Zero, "the second reload is in its swap while the first one is");
    Assert.That(backwards.Join(_timeout), Is.True);
    Assert.That(forwards.Join(_timeout), Is.True);

    Thread StartReload(string xml)
    {
      Thread reload = new(() => XmlConfigurator.Configure(hierarchy, Parse(xml))) { IsBackground = true };
      reload.Start();
      return reload;
    }
  }

  /// <summary>Sets the time after which a swap takes a write for a long one, until the test ends.</summary>
  private void SetLongWriteMillis(int millis)
  {
    _longWriteMillis ??= typeof(XmlHierarchyConfigurator).GetFieldValue<int>("_longWriteMillis");
    typeof(XmlHierarchyConfigurator).SetFieldValue("_longWriteMillis", millis);
  }

  private static ReaderWriterLockSlim AppenderLock(ILogger logger)
    => logger.GetFieldValue<log4net.Util.ReaderWriterLock>("_appenderLock").GetFieldValue<ReaderWriterLockSlim>("_readerWriterLock");

  private static XmlElement Parse(string xml)
  {
    XmlDocument document = new();
    document.LoadXml(xml);
    return document.DocumentElement!;
  }

  private static void Log(ILoggerRepository repository, string loggerName, string message)
    => repository.GetLogger(loggerName).Log(typeof(XmlConfiguratorReconfigurationTest), Level.Info, message, null);

  /// <summary>Writes a configuration whose single appender throws on activation.</summary>
  private static void WriteThrowing(FileInfo configFile)
  {
    using (StreamWriter writer = configFile.CreateText())
    {
      writer.Write("""
        <log4net>
          <appender name="throwing" type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+ThrowingAppender, log4net.Tests">
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%message%newline" />
            </layout>
          </appender>
          <root>
            <level value="ALL" />
            <appender-ref ref="throwing" />
          </root>
        </log4net>
        """);
    }

    configFile.Refresh();
  }

  /// <summary>Writes a configuration whose first appender throws and whose second one works.</summary>
  private static void WriteThrowingThenWorking(FileInfo configFile, AutoTempFolder folder)
  {
    using (StreamWriter writer = configFile.CreateText())
    {
      writer.Write($"""
        <log4net>
          <appender name="throwing" type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+ThrowingAppender, log4net.Tests">
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%message%newline" />
            </layout>
          </appender>
          <appender name="working" type="log4net.Appender.FileAppender">
            <file value="{Path.Combine(folder.Path, "log.log")}" />
            <lockingModel type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+RecordingLock, log4net.Tests" />
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%message%newline" />
            </layout>
          </appender>
          <root>
            <level value="ALL" />
            <appender-ref ref="throwing" />
            <appender-ref ref="working" />
          </root>
        </log4net>
        """);
    }

    configFile.Refresh();
  }

  /// <summary>Writes a configuration whose failing forwarder holds the appender root holds.</summary>
  private static void WriteThrowingForwarder(FileInfo configFile, AutoTempFolder folder)
  {
    using (StreamWriter writer = configFile.CreateText())
    {
      writer.Write($"""
        <log4net>
          <appender name="working" type="log4net.Appender.FileAppender">
            <file value="{Path.Combine(folder.Path, "log.log")}" />
            <lockingModel type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+RecordingLock, log4net.Tests" />
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%message%newline" />
            </layout>
          </appender>
          <appender name="forwarder" type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+ThrowingForwarder, log4net.Tests">
            <appender-ref ref="working" />
          </appender>
          <root>
            <level value="ALL" />
            <appender-ref ref="working" />
            <appender-ref ref="forwarder" />
          </root>
        </log4net>
        """);
    }

    configFile.Refresh();
  }

  /// <summary>Writes a configuration naming its single appender after the pass.</summary>
  private static void Write(FileInfo configFile, AutoTempFolder folder, string appenderName)
  {
    using (StreamWriter writer = configFile.CreateText())
    {
      writer.Write($"""
        <log4net>
          <appender name="{appenderName}" type="log4net.Appender.FileAppender">
            <file value="{Path.Combine(folder.Path, "log.log")}" />
            <lockingModel type="log4net.Tests.Config.XmlConfiguratorReconfigurationTest+RecordingLock, log4net.Tests" />
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%message%newline" />
            </layout>
          </appender>
          <root>
            <level value="ALL" />
            <appender-ref ref="{appenderName}" />
          </root>
        </log4net>
        """);
    }

    configFile.Refresh();
  }
}
