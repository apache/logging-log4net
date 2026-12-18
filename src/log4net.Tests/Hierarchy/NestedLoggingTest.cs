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
using System.Linq;
using System.Threading;
using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository.Hierarchy;
using log4net.Tests.Appender;
using log4net.Util;
using NUnit.Framework;

namespace log4net.Tests.Hierarchy;

/// <summary>
/// Tests a logging call that logs again while an appender writes its event, with a logger that is being changed.
/// </summary>
/// <remarks>
/// The hierarchies are not registered with <see cref="LogManager"/>: if the threads of a test wait for
/// each other, the exit of the test process must not wait for them.
/// </remarks>
[TestFixture]
public sealed class NestedLoggingTest
{
  /// <summary>Shorter than the limit of a logging call, so a test also fails when a call waits for the whole limit.</summary>
  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

  /// <summary>Runs an action while an appender renders it.</summary>
  private sealed class ActsWhileItRenders(Action action)
  {
    /// <inheritdoc/>
    public override string ToString()
    {
      action();
      return "outer";
    }
  }

  /// <summary>Stays in <see cref="OnClose"/> until the test lets it go.</summary>
  private sealed class ParksOnClose(ManualResetEventSlim closing, ManualResetEventSlim release) : AppenderSkeleton
  {
    /// <inheritdoc/>
    protected override void OnClose()
    {
      closing.Set();
      release.Wait(_timeout);
    }

    /// <inheritdoc/>
    protected override void Append(LoggingEvent loggingEvent)
    { }
  }

  /// <summary>
  /// A reload and a logging call that logs again while it renders waited for each other, forever.
  /// </summary>
  [TestCase("Audit", "Order")]
  [TestCase("Order", "Audit")]
  public void AReloadDoesNotDeadlockWithALoggingCallThatLogsWhileItRenders(string outer, string inner)
  {
    Repository.Hierarchy.Hierarchy hierarchy = new();
    XmlDocument config = new();
    config.LoadXml($"""
      <log4net>
        <appender name="File" type="{typeof(StringAppender).AssemblyQualifiedName}">
          <layout type="log4net.Layout.PatternLayout" value="%message" />
        </appender>
        <root>
          <level value="INFO" />
          <appender-ref ref="File" />
        </root>
        <logger name="Audit" additivity="false">
          <appender-ref ref="File" />
        </logger>
      </log4net>
      """);
    XmlConfigurator.Configure(hierarchy, config.DocumentElement!);

    Logger[] named = [hierarchy.Root, (Logger)hierarchy.GetLogger("Audit")];
    using ManualResetEventSlim rendering = new();
    ActsWhileItRenders order = new(() =>
    {
      rendering.Set();
      SpinWait.SpinUntil(() => named.Any(IsBeingChanged), _timeout);
      Log(hierarchy.GetLogger(inner), "inner");
    });
    Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Log(hierarchy.GetLogger(outer), order)));
    Assert.That(rendering.Wait(_timeout), Is.True);
    Thread reload = Start(() => XmlConfigurator.Configure(hierarchy, config.DocumentElement!));

    Assert.That(request.Join(_timeout), Is.True, "the logging call did not return");
    Assert.That(reload.Join(_timeout), Is.True, "the reload did not return");
  }

  /// <summary>A nested call skips a logger that is being changed and says so, it does not wait.</summary>
  [Test]
  public void ANestedCallSkipsALoggerThatIsBeingChanged()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    using ManualResetEventSlim closing = new();
    using ManualResetEventSlim release = new();
    Logger changing = AddLogger(hierarchy, "Changing", new ParksOnClose(closing, release));
    Logger writing = AddLogger(hierarchy, "Writing", new StringAppender { Layout = new PatternLayout("%message") });
    Thread change = Start(() => changing.ReplaceAppenders([new StringAppender()]));
    Assert.That(closing.Wait(_timeout), Is.True);

    List<LogLog> messages = [];
    Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      Log(writing, new ActsWhileItRenders(() =>
      {
        Log(writing, "dropped by the appender that is writing");
        Log(changing, "inner");
      }));
    }));
    bool hasReturned = request.Join(_timeout);
    release.Set();

    Assert.That(hasReturned, Is.True, "the nested call waited");
    Assert.That(change.Join(_timeout), Is.True);
    Assert.That(messages.Select(message => message.Message),
      Has.One.EqualTo("Logger [Changing] is being changed: skipped its appenders for an event that was logged while another event was written."));
    Assert.That(hierarchy.Invoke<bool>("get_EmittedNoAppenderWarning", []), Is.False, "the logger has appenders");
  }

  /// <summary>
  /// Closing or activating an appender can wait for a thread that logs, so a logging call does not wait forever.
  /// </summary>
  [Test]
  public void ALoggingCallGivesUpWhenTheChangeDoesNotEnd()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    using ManualResetEventSlim closing = new();
    using ManualResetEventSlim release = new();
    Logger changing = AddLogger(hierarchy, "Changing", new ParksOnClose(closing, release));
    Thread change = Start(() => changing.ReplaceAppenders([new StringAppender()]));
    Assert.That(closing.Wait(_timeout), Is.True);

    List<LogLog> messages = [];
    int original = typeof(Logger).GetFieldValue<int>("_maxWaitMillis");
    typeof(Logger).SetFieldValue("_maxWaitMillis", 50);
    try
    {
      Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(() =>
      {
        using LogLog.LogReceivedAdapter _ = new(messages);
        Log(changing, "event");
      }));
      Assert.That(request.Join(_timeout), Is.True, "the logging call waited");
    }
    finally
    {
      typeof(Logger).SetFieldValue("_maxWaitMillis", original);
      release.Set();
    }

    Assert.That(original, Is.EqualTo(10_000));
    Assert.That(change.Join(_timeout), Is.True);
    Assert.That(messages.Select(message => message.Message),
      Is.EqualTo(new[] { "Logger [Changing] is being changed: skipped its appenders for an event after 50 ms." }));
  }

  /// <summary>
  /// The field of the appenders was null while they were replaced, and a logging call skips such a logger.
  /// </summary>
  [Test]
  public void ALoggingCallWaitsWhileTheAppendersAreReplaced()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    Logger changing = AddLogger(hierarchy, "Changing", new StringAppender());
    StringAppender incoming = new() { Layout = new PatternLayout("%message") };
    Thread? request = null;

    changing.ReplaceAppenders(LogsWhileItIsRead());

    Assert.That(request!.Join(_timeout), Is.True);
    Assert.That(incoming.GetString(), Is.EqualTo("event"));

    IEnumerable<IAppender> LogsWhileItIsRead()
    {
      request = Start(() => Log(changing, "event"));
      SpinWait.SpinUntil(() => AppenderLock(changing).WaitingReadCount > 0 || !request.IsAlive, _timeout);
      yield return incoming;
    }
  }

  /// <summary>The limit is for the logging call, not for each logger that it passes.</summary>
  [Test]
  public void ALoggingCallWaitsOnceForAllItsLoggers()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    Logger parent = AddLogger(hierarchy, "Parent", new StringAppender());
    Logger child = AddLogger(hierarchy, "Parent.Child", new StringAppender());
    child.Additivity = true;
    ReaderWriterLockSlim[] locks = [AppenderLock(parent), AppenderLock(child)];
    int original = typeof(Logger).GetFieldValue<int>("_maxWaitMillis");
    typeof(Logger).SetFieldValue("_maxWaitMillis", 50);
    // After the first wait a second one would be longer than the test.
    LogReceivedEventHandler waitLonger = (_, _) => typeof(Logger).SetFieldValue("_maxWaitMillis", 60_000);
    LogLog.LogReceived += waitLonger;
    foreach (ReaderWriterLockSlim appenderLock in locks)
    {
      appenderLock.EnterWriteLock();
    }

    try
    {
      Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(() => Log(child, "event")));
      Assert.That(request.Join(_timeout), Is.True, "the logging call waited again");
    }
    finally
    {
      LogLog.LogReceived -= waitLonger;
      typeof(Logger).SetFieldValue("_maxWaitMillis", original);
      foreach (ReaderWriterLockSlim appenderLock in locks)
      {
        appenderLock.ExitWriteLock();
      }
    }
  }

  /// <summary>
  /// A trace listener or a handler can log the warning through log4net. That event is skipped too, without another warning.
  /// </summary>
  [Test]
  public void AWarningThatIsLoggedDoesNotWarnAgain()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    Logger changing = AddLogger(hierarchy, "Changing", new StringAppender());
    Logger writing = AddLogger(hierarchy, "Writing", new StringAppender { Layout = new PatternLayout("%message") });
    int warnings = 0;
    LogReceivedEventHandler logs = (_, _) =>
    {
      // Without the limit a red run ends the test process with a stack overflow.
      if (Interlocked.Increment(ref warnings) < 10)
      {
        Log(changing, "warning");
      }
    };
    LogLog.LogReceived += logs;
    AppenderLock(changing).EnterWriteLock();
    try
    {
      Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(
        () => Log(writing, new ActsWhileItRenders(() => Log(changing, "inner")))));
      Assert.That(request.Join(_timeout), Is.True);
    }
    finally
    {
      AppenderLock(changing).ExitWriteLock();
      LogLog.LogReceived -= logs;
    }

    Assert.That(warnings, Is.EqualTo(1));
  }

  /// <summary>Each skipped event warns, also the second one of a thread, and the warning names the logger that was skipped.</summary>
  [Test]
  public void EachSkipWarnsAndNamesTheSkippedLogger()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    Logger parent = AddLogger(hierarchy, "Parent", new StringAppender());
    ILogger child = hierarchy.GetLogger("Parent.Child");
    List<LogLog> messages = [];
    int original = typeof(Logger).GetFieldValue<int>("_maxWaitMillis");
    typeof(Logger).SetFieldValue("_maxWaitMillis", 50);
    AppenderLock(parent).EnterWriteLock();
    try
    {
      Thread request = Start(() => LogLog.ExecuteWithoutEmittingInternalMessages(() =>
      {
        using LogLog.LogReceivedAdapter _ = new(messages);
        Log(child, "first");
        Log(child, "second");
      }));
      Assert.That(request.Join(_timeout), Is.True);
    }
    finally
    {
      AppenderLock(parent).ExitWriteLock();
      typeof(Logger).SetFieldValue("_maxWaitMillis", original);
    }

    const string Warning = "Logger [Parent] is being changed: skipped its appenders for an event after 50 ms.";
    Assert.That(messages.Select(message => message.Message), Is.EqualTo(new[] { Warning, Warning }));
  }

  /// <summary>A nested call writes as before while nothing changes its logger.</summary>
  [Test]
  public void ANestedCallWritesWhenNothingChangesItsLogger()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    StringAppender inner = new() { Layout = new PatternLayout("%message") };
    Logger quiet = AddLogger(hierarchy, "Quiet", inner);
    Logger writing = AddLogger(hierarchy, "Writing", new StringAppender { Layout = new PatternLayout("%message") });

    Log(writing, new ActsWhileItRenders(() => Log(quiet, "inner")));

    Assert.That(inner.GetString(), Is.EqualTo("inner"));
  }

  /// <summary>Only a nested call skips: the next call of the same thread waits for the change and is written.</summary>
  [Test]
  public void ACallAfterANestedOneWaitsForTheChange()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    using ManualResetEventSlim closing = new();
    using ManualResetEventSlim release = new();
    Logger changing = AddLogger(hierarchy, "Changing", new ParksOnClose(closing, release));
    Logger writing = AddLogger(hierarchy, "Writing", new StringAppender { Layout = new PatternLayout("%message") });
    StringAppender incoming = new() { Layout = new PatternLayout("%message") };
    Thread change = Start(() => changing.ReplaceAppenders([incoming]));
    Assert.That(closing.Wait(_timeout), Is.True);

    Thread request = Start(() =>
    {
      Log(writing, new ActsWhileItRenders(() => Log(writing, "dropped by the appender that is writing")));
      Log(changing, "after");
    });
    SpinWait.SpinUntil(() => AppenderLock(changing).WaitingReadCount > 0 || !request.IsAlive, _timeout);
    release.Set();

    Assert.That(request.Join(_timeout), Is.True);
    Assert.That(change.Join(_timeout), Is.True);
    Assert.That(incoming.GetString(), Is.EqualTo("after"));
  }

  private static Logger AddLogger(Repository.Hierarchy.Hierarchy hierarchy, string name, IAppender appender)
  {
    Logger logger = (Logger)hierarchy.GetLogger(name);
    logger.Additivity = false;
    logger.AddAppender(appender);
    return logger;
  }

  private static void Log(ILogger logger, object message)
    => logger.Log(typeof(NestedLoggingTest), Level.Info, message, null);

  private static Thread Start(Action action)
  {
    Thread thread = new(() => action()) { IsBackground = true };
    thread.Start();
    return thread;
  }

  /// <summary>Tells whether a writer holds the lock of the logger or waits for it.</summary>
  private static bool IsBeingChanged(Logger logger)
  {
    ReaderWriterLockSlim appenderLock = AppenderLock(logger);
    if (appenderLock.WaitingWriteCount > 0 || !appenderLock.TryEnterReadLock(0))
    {
      return true;
    }

    appenderLock.ExitReadLock();
    return false;
  }

  private static ReaderWriterLockSlim AppenderLock(Logger logger)
    => logger.GetFieldValue<log4net.Util.ReaderWriterLock>("_appenderLock").GetFieldValue<ReaderWriterLockSlim>("_readerWriterLock");
}
