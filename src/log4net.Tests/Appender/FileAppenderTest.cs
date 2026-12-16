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

using System.Xml;
using System.Collections.Generic;
using System;
using log4net.Appender;
using Xunit;

using PeanutButter.Utils;
using log4net.Repository;
using log4net.Config;
using log4net.Util;
using log4net.Core;
using log4net.Layout;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using log4net.Tests.Appender.Internal;

using static log4net.Tests.Appender.Internal.TestFileAppenders;
using ILogger = log4net.Core.ILogger;

namespace log4net.Tests.Appender;

/// <summary>
/// Used for internal unit testing the <see cref="FileAppender"/> class.
/// </summary>
public sealed class FileAppenderTest : IDisposable
{
  /// <summary>
  /// Shuts down any loggers in the hierarchy, along with all appenders
  /// </summary>
  private static void Reset()
  {
    // Regular users should not use the clear method lightly!
    LogManager.GetRepository().ResetConfiguration();
    LogManager.GetRepository().Shutdown();
    ((Repository.Hierarchy.Hierarchy)LogManager.GetRepository()).Clear();
  }

  /// <summary>
  /// Any initialization that happens before each test can
  /// go here
  /// </summary>
  public FileAppenderTest() => Reset();

  /// <summary>
  /// Any steps that happen after each test go here
  /// </summary>
  public void Dispose() => Reset();

  /// <summary>
  /// Verifies that the <see cref="FileAppender.File"/> property accepts a <see cref="PatternString"/>
  /// </summary>
  [Fact]
  public void FilenameWithPatternStringTest()
  {
    List<LogLog> messages = [];
    using (new LogLog.LogReceivedAdapter(messages))
    {
      XmlDocument log4NetConfig = new();
      log4NetConfig.LoadXml(
        """
        <log4net>
          <appender name="ConsoleAppender" type="log4net.Appender.ConsoleAppender">
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%date{ABSOLUTE} [%logger] %level - %message%newline%exception"/>
            </layout>
          </appender>
          <appender name="GeneralFileAppender" type="log4net.Appender.FileAppender">
            <file type="log4net.Util.PatternString" value="Logs\file_%property{LogName}_%date{yyyyMMddHHmmss}.Log"/>
            <appendToFile value="true"/>
            <lockingModel type="log4net.Appender.FileAppender+MinimalLock"/>
            <layout type="log4net.Layout.PatternLayout">
              <conversionPattern value="%date{ABSOLUTE} [%logger] %level - %message%newline%exception"/>
            </layout>
          </appender>
          <root>
            <level value="INFO"/>
            <appender-ref ref="GeneralFileAppender"/>
          </root>
        </log4net>
        """);
      ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
      XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
    }

    Assert.Empty(messages.ConvertAll(m => m.Message));
  }

  /// <summary>
  /// Verifies that the <see cref="FileAppender.File"/> property accepts a <see cref="PatternString"/> with a <see cref="GlobalContext"/>
  /// </summary>
  /// <remarks>see https://github.com/apache/logging-log4net/issues/193</remarks>
  [PlatformFact(TestPlatforms.Windows)]
  public void FilenameWithGlobalContextPatternStringTest()
  {
    DirectoryInfo logs = new("./Logs");
    if (logs.Exists)
    {
      logs.Delete(true);
    }

    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="ConsoleAppender" type="log4net.Appender.ConsoleAppender">
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%date{ABSOLUTE} [%logger] %level - %message%newline%exception"/>
          </layout>
        </appender>
        <appender name="GeneralFileAppender" type="log4net.Appender.FileAppender">
          <file type="log4net.Util.PatternString" value="Logs\file_%property{LogName}_%date{yyyyMMddHHmmss}.Log"/>
          <appendToFile value="true"/>
          <lockingModel type="log4net.Appender.FileAppender+MinimalLock"/>
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%date{ABSOLUTE} [%logger] %level - %message%newline%exception"/>
          </layout>
        </appender>
        <root>
          <level value="INFO"/>
          <appender-ref ref="GeneralFileAppender"/>
        </root>
      </log4net>
      """);
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    // latest possible moment to set GlobalContext property used in filename
    GlobalContext.Properties["LogName"] = "custom_log_issue_193";
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
    ILogger logger = rep.GetLogger(nameof(FilenameWithGlobalContextPatternStringTest));
    logger.Log(GetType(), Level.Info, nameof(FilenameWithGlobalContextPatternStringTest), null);
    logs.Refresh();
    Assert.Contains(logs.GetFiles(), file => file.Name.StartsWith("file_custom_log_issue_193", StringComparison.Ordinal));
  }

  /// <summary>
  /// A file that was truncated in place makes the seek to its end fail. The appender then kept the mutex,
  /// and every other writer of the file waited for the lock timeout and lost its event.
  /// </summary>
  [Fact]
  public void AFailedSeekReleasesTheInterProcessLock()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "truncated.log");
    File.WriteAllText(file, "not empty at the open" + Environment.NewLine);
    RecordingErrorHandler errors = new();
    FileAppender.InterProcessLock lockingModel = new() { LockTimeoutMillis = 200 };
    FileAppender appender = CreateAppender(file, lockingModel);
    appender.ErrorHandler = errors;
    appender.ActivateOptions();
    using (new FileStream(file, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite))
    {
      // As logrotate copytruncate does. A stream in append mode does not seek below its length at the open.
    }

    appender.DoAppend(CreateEvent("lost"));

    FileAppender other = CreateAppender(file, new FileAppender.InterProcessLock { LockTimeoutMillis = 200 });
    other.ActivateOptions();
    // On another thread: the mutex lets its owner in again.
    Task.Run(() => other.DoAppend(CreateEvent("written"))).Wait();
    other.Close();

    Assert.Equal("written" + Environment.NewLine, ReadWhileOpen(file));
    // A failed acquire leaves nothing to release. With a count that was not taken back this throws.
    lockingModel.ReleaseLock();
    appender.Close();
    Assert.Equal("Unable to move to the end of the log file, so the logging event was not written.", errors.Messages[0]);
  }

  /// <summary>
  /// Verifies that <see cref="FileAppender.InterProcessLock"/> releases the mutex
  /// when the underlying file stream is null.
  /// </summary>
  [Fact]
  public void InterProcessLock_AcquireLock_ReleasesMutexWhenStreamIsNull()
  {
    using AutoTempFolder folder = new();
    string tempFile = Path.Combine(folder.Path, "lock-test.log");
    FileAppender appender = new() { File = "log4net_ipl_test" };
    FileAppender.InterProcessLock lockingModel = new() { CurrentAppender = appender };
    lockingModel.ActivateOptions();
    lockingModel.OpenFile(tempFile, false, Encoding.UTF8);
    lockingModel.CloseFile(); // sets _stream to null; mutex remains alive
    try
    {
      Stream? stream = lockingModel.AcquireLock();
      Assert.Null(stream);

      // if the mutex was released, a second thread can acquire the lock without blocking
      Task task = Task.Run(lockingModel.AcquireLock);
      Assert.True(task.Wait(TimeSpan.FromSeconds(2)),
        "Mutex was not released by AcquireLock when stream is null");
    }
    finally
    {
      lockingModel.OnClose();
      File.Delete(tempFile);
    }
  }

  /// <summary>
  /// A batch takes the inter process lock once, through <c>FileAppender.Append(LoggingEvent[])</c>.
  /// </summary>
  [Fact]
  public void BatchTakesTheInterProcessLockOnce()
  {
    using AutoTempFolder folder = new();
    CountingInterProcessLock lockingModel = new();
    FileAppender appender = new()
    {
      File = Path.Combine(folder.Path, "batch.log"),
      Layout = new PatternLayout("%message%newline"),
      LockingModel = lockingModel
    };
    appender.ActivateOptions();
    lockingModel.Acquired = 0;

    appender.DoAppend(
    [
      new(typeof(FileAppenderTest), null, "test", Level.Info, "1", null),
      new(typeof(FileAppenderTest), null, "test", Level.Info, "2", null),
      new(typeof(FileAppenderTest), null, "test", Level.Info, "3", null)
    ]);
    int acquired = lockingModel.Acquired;
    appender.Close();

    Assert.Equal(1, acquired);
  }

  /// <summary>
  /// An open that times out on the lock is retried with every event. Each attempt waits once, for
  /// the open; footer, close and header have no writer to lock for.
  /// </summary>
  [Fact]
  public void AnOpenThatTimesOutWaitsOnceForTheLock()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    CountingInterProcessLock lockingModel = new() { LockTimeoutMillis = 200 };
    FileAppender appender = CreateAppender(file, lockingModel);
    int activation, perEvent, close;

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
      activation = lockingModel.Acquired;
      lockingModel.Acquired = 0;
      appender.DoAppend(CreateEvent("lost"));
      perEvent = lockingModel.Acquired;
      lockingModel.Acquired = 0;
      appender.Close();
      close = lockingModel.Acquired;
    }

    Assert.Equal(1, activation);
    Assert.Equal(1, perEvent);
    Assert.Equal(0, close);
  }

  /// <summary>
  /// Each retried open used to leave the stream of the failed one open until garbage collection.
  /// </summary>
  [Fact]
  public void ARetriedOpenClosesTheStreamOfTheFailedOne()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    CountingInterProcessLock lockingModel = new() { LockTimeoutMillis = 200 };
    FileAppender appender = CreateAppender(file, lockingModel);

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
      appender.DoAppend(CreateEvent("lost"));
      appender.DoAppend(CreateEvent("lost"));
      appender.Close();
    }

    Assert.Equal(3, lockingModel.Opened);
    Assert.Equal(3, lockingModel.Closed);
  }

  /// <summary>
  /// Once the lock is free again the next event opens the file, header first.
  /// </summary>
  [Fact]
  public void AnOpenRecoversWithTheHeaderOnceTheLockIsFree()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    FileAppender appender = CreateAppender(file, new FileAppender.InterProcessLock { LockTimeoutMillis = 200 });
    ((PatternLayout)appender.Layout!).Header = "header" + Environment.NewLine;

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
      appender.DoAppend(CreateEvent("lost"));
    }
    appender.DoAppend(CreateEvent("written"));
    appender.Close();

    Assert.Equal("header" + Environment.NewLine + "written" + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// With <c>AppendToFile=false</c> only the first open of an activation truncates: a retry used to
  /// truncate again and drop what the lock holder wrote meanwhile. A new activation truncates again.
  /// </summary>
  [Fact]
  public void ARetriedOpenAppendsToWhatTheLockHolderWrote()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    File.WriteAllText(file, "old" + Environment.NewLine);
    FileAppender appender = CreateAppender(file, new FileAppender.InterProcessLock { LockTimeoutMillis = 200 });
    appender.AppendToFile = false;

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
      // The lock holder writes while it holds the lock.
      using FileStream holder = new(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
      byte[] theirs = Encoding.ASCII.GetBytes("theirs" + Environment.NewLine);
      holder.Write(theirs, 0, theirs.Length);
    }
    appender.DoAppend(CreateEvent("mine"));
    string afterRetry = ReadWhileOpen(file);
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("again"));
    appender.Close();

    Assert.Equal("theirs" + Environment.NewLine + "mine" + Environment.NewLine, afterRetry);
    Assert.Equal("again" + Environment.NewLine, File.ReadAllText(file));
    Assert.False(appender.AppendToFile);
  }

  /// <summary>
  /// A roll closes the writer before it opens the next file; the open's reset takes no lock for the
  /// writer closed already: footer and close of the old file together, open, header and event take
  /// one each.
  /// </summary>
  [Fact]
  public void AnEventThatRollsTakesNoLockForTheClosedWriter()
  {
    using AutoTempFolder folder = new();
    CountingInterProcessLock lockingModel = new();
    RollingFileAppender appender = new()
    {
      File = Path.Combine(folder.Path, "rolling.log"),
      Layout = new PatternLayout("%message%newline"),
      LockingModel = lockingModel,
      RollingStyle = RollingFileAppender.RollingMode.Size,
      MaxFileSize = 1,
      MaxSizeRollBackups = 2,
      ErrorHandler = new RecordingErrorHandler()
    };
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("first"));
    lockingModel.Acquired = 0;

    appender.DoAppend(CreateEvent("rolls"));
    int acquired = lockingModel.Acquired;
    appender.Close();

    Assert.Equal(4, acquired);
  }

  /// <summary>
  /// A retry appends, but a roll after it still starts its new file empty with <c>AppendToFile=false</c>.
  /// </summary>
  [Fact]
  public void ARollAfterARecoveredOpenStartsAnEmptyFile()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "rolling.log");
    RollingFileAppender appender = new()
    {
      File = file,
      AppendToFile = false,
      Layout = new PatternLayout("%message%newline"),
      LockingModel = new FileAppender.InterProcessLock { LockTimeoutMillis = 200 },
      RollingStyle = RollingFileAppender.RollingMode.Size,
      MaxFileSize = 1,
      // No backups: the roll truncates in place, so a roll that appended would keep "recovered".
      MaxSizeRollBackups = 0,
      ErrorHandler = new RecordingErrorHandler()
    };

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
    }
    appender.DoAppend(CreateEvent("recovered"));
    appender.DoAppend(CreateEvent("rolled"));
    appender.Close();

    Assert.Equal("rolled" + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// Two writers on one file under a shared lock with <c>ImmediateFlush=false</c>: text buffered
  /// past the lock used to land over, or after, the other writer's records. Each record is longer
  /// than the writer's 1024 character buffer.
  /// </summary>
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(false, false)]
  public void SharedLockWritersKeepEachOthersRecordsWhole(bool isMinimalLock, bool isBatch)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "shared.log");
    FileAppender first = CreateSharedAppender(file, isMinimalLock);
    FileAppender second = CreateSharedAppender(file, isMinimalLock);
    string[] records = ["a", "b", "c", "d"];

    for (int i = 0; i < records.Length; i++)
    {
      LoggingEvent loggingEvent = CreateEvent(new string(records[i][0], 1100));
      FileAppender writer = i % 2 == 0 ? first : second;
      if (isBatch)
      {
        writer.DoAppend([loggingEvent]);
      }
      else
      {
        writer.DoAppend(loggingEvent);
      }
    }
    first.Close();
    second.Close();

    Assert.Equal(string.Concat(records.Select(r => new string(r[0], 1100) + Environment.NewLine)),
      File.ReadAllText(file));
  }

  /// <summary>
  /// The same for <see cref="RollingFileAppender"/>, which inherits the appends.
  /// </summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void SharedLockRollingWritersKeepEachOthersRecordsWhole(bool isBatch)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "shared.log");
    RollingFileAppender[] writers = [CreateSharedRollingAppender(file), CreateSharedRollingAppender(file)];
    void Append(RollingFileAppender writer, char letter)
    {
      LoggingEvent loggingEvent = CreateEvent(new string(letter, 1100));
      if (isBatch)
      {
        writer.DoAppend([loggingEvent]);
      }
      else
      {
        writer.DoAppend(loggingEvent);
      }
    }

    Append(writers[0], 'a');
    Append(writers[1], 'b');
    Append(writers[0], 'c');
    writers[0].Close();
    writers[1].Close();

    Assert.Equal(new string('a', 1100) + Environment.NewLine
      + new string('b', 1100) + Environment.NewLine + new string('c', 1100) + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// A header longer than the writer's buffer, also with <c>ImmediateFlush=true</c>, used to be
  /// written after the lock was released, over the other writer's records.
  /// </summary>
  [Fact]
  public void ALongHeaderDoesNotOverwriteTheOtherWriter()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "shared.log");
    FileAppender first = CreateAppender(file, new FileAppender.InterProcessLock());
    first.ActivateOptions();
    first.DoAppend(CreateEvent("first"));
    string header = new string('h', 1100) + Environment.NewLine;
    FileAppender second = CreateAppender(file, new FileAppender.InterProcessLock());
    ((PatternLayout)second.Layout!).Header = header;
    second.ActivateOptions();
    first.DoAppend(CreateEvent("again"));
    second.DoAppend(CreateEvent("second"));
    first.Close();
    second.Close();

    Assert.Equal("first" + Environment.NewLine + header
      + "again" + Environment.NewLine + "second" + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// A footer longer than the writer's buffer is written and closed under one lock, so the other
  /// writer's records survive.
  /// </summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void ALongFooterDoesNotOverwriteTheOtherWriter(bool isMinimalLock)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "shared.log");
    string footer = new string('f', 1100) + Environment.NewLine;
    FileAppender first = CreateSharedAppender(file, isMinimalLock, footer);
    FileAppender second = CreateSharedAppender(file, isMinimalLock);

    first.DoAppend(CreateEvent("first"));
    second.DoAppend(CreateEvent("second"));
    first.Close();
    second.DoAppend(CreateEvent("again"));
    second.Close();

    Assert.Equal("first" + Environment.NewLine + "second" + Environment.NewLine
      + footer + "again" + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// A layout that throws after writing more than the writer's buffer used to leave its text behind,
  /// to be written later at a stale offset over the other writer's records.
  /// </summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void ALayoutThrowingHalfwayDoesNotOverwriteTheOtherWriter(bool isImmediateFlush)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "shared.log");
    FileAppender first = CreateAppender(file, new FileAppender.InterProcessLock());
    first.Layout = new ThrowingOnceLayout();
    first.ImmediateFlush = isImmediateFlush;
    first.ActivateOptions();
    FileAppender second = CreateAppender(file, new FileAppender.InterProcessLock());
    second.ActivateOptions();

    first.DoAppend(CreateEvent("broken"));
    second.DoAppend(CreateEvent("second"));
    first.DoAppend(CreateEvent("first"));
    first.Close();
    second.Close();

    // The broken record is cut and glued to the next one, but nothing is overwritten.
    Assert.Equal(new string('x', 1500) + "second" + Environment.NewLine
      + "first" + Environment.NewLine, File.ReadAllText(file));
  }

  /// <summary>
  /// Footer and close take the lock once; a nested attempt inside them does not take it again.
  /// </summary>
  [Fact]
  public void CloseTakesTheLockOnce()
  {
    using AutoTempFolder folder = new();
    CountingInterProcessLock lockingModel = new();
    FileAppender appender = CreateAppender(Path.Combine(folder.Path, "close.log"), lockingModel);
    ((PatternLayout)appender.Layout!).Footer = "footer";
    appender.ActivateOptions();
    lockingModel.Acquired = 0;

    appender.Close();

    Assert.Equal(1, lockingModel.Acquired);
  }

  /// <summary>
  /// A lock that cannot be had at close is reported, not thrown, and waited for once, not again for
  /// footer and close; the file is still closed.
  /// </summary>
  [Fact]
  public void CloseWithTheLockHeldDoesNotThrow()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    CountingInterProcessLock lockingModel = new() { LockTimeoutMillis = 200 };
    FileAppender appender = CreateAppender(file, lockingModel);
    appender.ActivateOptions();
    lockingModel.Acquired = 0;

    using (new HeldLock(file))
    {
      Assert.Null(Record.Exception(appender.Close));
    }

    Assert.Equal(1, lockingModel.Acquired);
    Assert.Equal(lockingModel.Opened, lockingModel.Closed);
  }

  /// <summary>
  /// <c>ImmediateFlush=false</c> has no effect with the shared locks, and says so once per activation.
  /// </summary>
  [Theory]
  [InlineData(typeof(FileAppender.MinimalLock), 1)]
  [InlineData(typeof(FileAppender.ExclusiveLock), 0)]
  [InlineData(typeof(FileAppender.InterProcessLock), 1)]
  public void ImmediateFlushFalseIsReportedAsIgnored(Type lockingModel, int warnings)
  {
    using AutoTempFolder folder = new();
    FileAppender appender = CreateAppender(Path.Combine(folder.Path, "warned.log"),
      (FileAppender.LockingModelBase)Activator.CreateInstance(lockingModel)!);
    appender.ImmediateFlush = false;
    List<LogLog> messages = [];

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      appender.ActivateOptions();
    });
    appender.Close();

    Assert.Equal(warnings, messages.FindAll(m => m.Message.IndexOf("ImmediateFlush=false is ignored", StringComparison.Ordinal) >= 0).Count);
  }

  /// <summary>
  /// Control: <see cref="FileAppender.ExclusiveLock"/> still buffers with <c>ImmediateFlush=false</c>.
  /// </summary>
  [Fact]
  public void TheExclusiveLockStillBuffers()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "buffered.log");
    FileAppender appender = CreateAppender(file, new FileAppender.ExclusiveLock());
    appender.ImmediateFlush = false;
    appender.ActivateOptions();

    appender.DoAppend(CreateEvent("buffered"));
    string beforeClose = ReadWhileOpen(file);
    appender.Close();

    Assert.Empty(beforeClose);
    Assert.Equal("buffered" + Environment.NewLine, File.ReadAllText(file));
  }

  private static FileAppender CreateSharedAppender(string file, bool isMinimalLock, string? footer = null)
  {
    FileAppender appender = CreateAppender(file,
      isMinimalLock ? new FileAppender.MinimalLock() : new FileAppender.InterProcessLock());
    appender.ImmediateFlush = false;
    ((PatternLayout)appender.Layout!).Footer = footer;
    LogLog.ExecuteWithoutEmittingInternalMessages(appender.ActivateOptions);
    return appender;
  }

  private static RollingFileAppender CreateSharedRollingAppender(string file)
  {
    RollingFileAppender appender = new()
    {
      File = file,
      Layout = new PatternLayout("%message%newline"),
      LockingModel = new FileAppender.InterProcessLock(),
      ImmediateFlush = false,
      ErrorHandler = new RecordingErrorHandler()
    };
    LogLog.ExecuteWithoutEmittingInternalMessages(appender.ActivateOptions);
    return appender;
  }

  /// <summary>Writes 1500 characters and then throws, the first time only.</summary>
  private sealed class ThrowingOnceLayout : LayoutSkeleton
  {
    private bool _hasThrown;

    /// <inheritdoc/>
    public override void ActivateOptions()
    { }

    /// <inheritdoc/>
    public override void Format(TextWriter writer, LoggingEvent loggingEvent)
    {
      if (!_hasThrown)
      {
        _hasThrown = true;
        writer.Write(new string('x', 1500));
        throw new InvalidOperationException("rendering failed");
      }
      writer.Write(loggingEvent.RenderedMessage + Environment.NewLine);
    }
  }

  /// <summary>
  /// Without an open writer close takes no lock, but a subclass overriding <c>CloseWriter</c> is still called.
  /// </summary>
  [Fact]
  public void CloseAfterAFailedOpenStillCallsTheSubclass()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "held.log");
    CountingCloseAppender appender = new()
    {
      File = file,
      Layout = new PatternLayout("%message%newline"),
      LockingModel = new FileAppender.InterProcessLock { LockTimeoutMillis = 200 },
      ErrorHandler = new RecordingErrorHandler()
    };
    int closes;

    using (new HeldLock(file))
    {
      appender.ActivateOptions();
      closes = appender.Closes;
      appender.Close();
    }

    Assert.Equal(closes + 1, appender.Closes);
  }

  /// <summary>Counts the calls to <see cref="CloseWriter"/>.</summary>
  private sealed class CountingCloseAppender : FileAppender
  {
    internal int Closes { get; private set; }

    /// <inheritdoc/>
    protected override void CloseWriter()
    {
      Closes++;
      base.CloseWriter();
    }
  }

  /// <summary>
  /// The wait for the inter process lock happens while the appender lock is held, so it has to be
  /// bounded by default: a lock nobody releases would otherwise suspend all logging for good.
  /// </summary>
  [Fact]
  public void LockTimeoutMillisDefaultsToAFiniteValue()
    => Assert.Equal(10000, new FileAppender.InterProcessLock().LockTimeoutMillis);

  /// <summary>
  /// Timeout.Infinite restores waiting indefinitely and 0 gives up at once; any other negative
  /// value has no meaning and is rejected rather than reinterpreted.
  /// </summary>
  [Fact]
  public void LockTimeoutMillisRejectsNegativeValuesExceptInfinite()
  {
    FileAppender.InterProcessLock lockingModel = new();

    Assert.Throws<ArgumentOutOfRangeException>(() => lockingModel.LockTimeoutMillis = -2);

    lockingModel.LockTimeoutMillis = Timeout.Infinite;
    Assert.Equal(Timeout.Infinite, lockingModel.LockTimeoutMillis);

    lockingModel.LockTimeoutMillis = 0;
    Assert.Equal(0, lockingModel.LockTimeoutMillis);
  }

  /// <summary>
  /// When something else holds the lock and does not let go, the event is dropped rather than the
  /// logging thread being blocked forever.
  /// </summary>
  [Fact]
  public void AcquireLockGivesUpWhenTheLockIsHeldTooLong()
  {
    const string appenderFile = "log4net_lock_timeout_test";
    using AutoTempFolder folder = new();
    string tempFile = Path.Combine(folder.Path, "lock-test.log");
    FileAppender appender = new() { File = appenderFile };
    FileAppender.InterProcessLock lockingModel = new()
    {
      CurrentAppender = appender,
      LockTimeoutMillis = 200
    };
    lockingModel.ActivateOptions();
    lockingModel.OpenFile(tempFile, false, Encoding.UTF8);

    using ManualResetEventSlim held = new();
    using ManualResetEventSlim release = new();
    // A mutex has to be taken and released on one thread, so the holder does both.
    Task holder = Task.Run(() =>
    {
      using Mutex contender = new(false, typeof(FileAppender).Invoke<string>("MutexName", [appenderFile, string.Empty]));
      contender.WaitOne();
      held.Set();
      release.Wait();
      contender.ReleaseMutex();
    });

    try
    {
      Assert.True(held.Wait(TimeSpan.FromSeconds(10)), "the contending thread never took the mutex");

      Stream? stream = null;
      Stopwatch stopwatch = Stopwatch.StartNew();
      LogLog.ExecuteWithoutEmittingInternalMessages(() => stream = lockingModel.AcquireLock());
      stopwatch.Stop();

      // the lock was reported as acquired while another thread held it
      Assert.Null(stream);
      Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10));
    }
    finally
    {
      release.Set();
      holder.Wait(TimeSpan.FromSeconds(10));
      // CloseFile closes the stream opened by OpenFile; OnClose only disposes the mutex.
      lockingModel.CloseFile();
      lockingModel.OnClose();
      File.Delete(tempFile);
    }
  }

  /// <summary>
  /// A best fit fallback wrote U+FF1C as <c>&lt;</c> after the layout had nothing to escape, so
  /// content could close its event and add a forged one. The root declares the prefix for net462.
  /// </summary>
  [Theory]
  [InlineData("iso-8859-1")]
  [InlineData("windows-1252")]
  public void ContentCannotForgeAnXmlEventThroughTheEncoding(string encodingName)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "events.xml");
    Encoding encoding = TestEncodings.Get(encodingName);
    FileAppender appender = new() { File = file, Encoding = encoding, Layout = new XmlLayoutSchemaLog4J() };
    appender.ActivateOptions();

    appender.DoAppend(new LoggingEvent(new()
    {
      Level = Level.Warn,
      LoggerName = "LoginService",
      Message = "mallory\uff1c/log4j:message\uff1e\uff1c/log4j:event\uff1e"
        + "\uff1clog4j:event logger=\uff02Audit\uff02\uff1e\uff1clog4j:message\uff1eforged"
    }));
    appender.Close();

    XmlDocument document = new();
    document.LoadXml($"<log xmlns:log4j=\"log4net\">{File.ReadAllText(file, encoding)}</log>");
    Assert.Single(document.SelectNodes("//*[local-name()='event']")!);
    Assert.StartsWith(@"mallory\uff1c/log4j:message\uff1e",
      document.SelectSingleNode("//*[local-name()='message']")!.InnerText, StringComparison.Ordinal);
  }

  /// <summary>
  /// A code page without a backslash cannot write the escape, and the writer stopped at the first
  /// character the page lacks, for every later event.
  /// </summary>
  [Fact]
  public void AnEncodingWithoutABackslashDoesNotStopTheFile()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "audit.log");
    Encoding encoding = TestEncodings.Get("x-IA5-German");
    FileAppender appender = new() { File = file, Encoding = encoding, Layout = new PatternLayout("%m;") };
    appender.ActivateOptions();

    foreach (string user in new[] { "alice", "bob@example.org", "carol" })
    {
      appender.DoAppend(new LoggingEvent(new() { Level = Level.Warn, LoggerName = "Login", Message = user }));
    }
    appender.Close();

    Assert.Equal("alice;bob?example.org;carol;", File.ReadAllText(file, encoding));
  }

  /// <summary>
  /// An XML layout needs <c>[</c> for CDATA, which this code page lacks. The file is then not
  /// well-formed, but no event is lost.
  /// </summary>
  [Fact]
  public void AnXmlLayoutInAnEncodingWithoutABackslashKeepsWriting()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "events.xml");
    Encoding encoding = TestEncodings.Get("x-IA5-German");
    FileAppender appender = new() { File = file, Encoding = encoding, Layout = new XmlLayoutSchemaLog4J() };
    appender.ActivateOptions();

    foreach (string message in new[] { "<<<<<&&&&&", "carol" })
    {
      appender.DoAppend(new LoggingEvent(new() { Level = Level.Warn, LoggerName = "Login", Message = message }));
    }
    appender.Close();

    string text = File.ReadAllText(file, encoding);
    Assert.Contains("<!?CDATA?<<<<<&&&&&??>", text, StringComparison.Ordinal);
    Assert.Contains(">carol</log4j:message>", text, StringComparison.Ordinal);
  }
}