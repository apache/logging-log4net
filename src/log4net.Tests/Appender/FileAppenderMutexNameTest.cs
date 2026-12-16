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
using System.IO;
using System.Text;
using System.Threading;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using log4net.Util;

using Xunit;

using PeanutButter.Utils;

namespace log4net.Tests.Appender;

/// <summary>The mutex name the file lock and the rolling lock derive from the log file path.</summary>
public sealed class FileAppenderMutexNameTest
{
  /// <summary>Records what the appender had resolved by the time the locking model was activated.</summary>
  private sealed class RecordingLock : FileAppender.LockingModelBase
  {
    internal string? FileAtActivation { get; private set; }

    /// <inheritdoc/>
    public override void ActivateOptions() => FileAtActivation = CurrentAppender?.File;

    /// <inheritdoc/>
    public override Stream? AcquireLock() => Stream.Null;

    /// <inheritdoc/>
    public override void ReleaseLock()
    { }

    /// <inheritdoc/>
    public override void OpenFile(string filename, bool append, Encoding encoding)
    { }

    /// <inheritdoc/>
    public override void CloseFile()
    { }

    /// <inheritdoc/>
    public override void OnClose()
    { }
  }

  /// <summary>
  /// The model was activated before the path was resolved, so a relative and an absolute spelling
  /// of one file never shared a mutex.
  /// </summary>
  [Fact]
  public void TheLockingModelIsActivatedAfterThePathIsResolved()
  {
    RecordingLock model = new();
    FileAppender appender = new()
    {
      File = "mutex-name-test.log",
      Layout = new PatternLayout("%message%newline"),
      LockingModel = model,
      ErrorHandler = new Internal.RecordingErrorHandler()
    };

    try
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(appender.ActivateOptions);

      // the locking model was never activated
      Assert.NotNull(model.FileAtActivation);
      Assert.True(Path.IsPathRooted(model.FileAtActivation!),
        "the locking model named its mutex after an unresolved path");
      Assert.EndsWith("mutex-name-test.log", model.FileAtActivation, StringComparison.Ordinal);
    }
    finally
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(appender.Close);
      string written = appender.File!;
      if (File.Exists(written))
      {
        File.Delete(written);
      }
    }
  }

  /// <summary>A name past the Unix limit took the appender down before anything was logged.</summary>
  [Fact]
  public void ADeepPathStillActivates()
  {
    using AutoTempFolder folder = new();

    // Over the 255 character mutex name limit once "_rolling" is added, under the 260 Windows
    // still enforces on net462.
    string leaf = new('d', 250 - folder.Path.Length - "roll.log".Length - 2);
    string directory = Path.Combine(folder.Path, leaf);
    Directory.CreateDirectory(directory);
    string file = Path.Combine(directory, "roll.log");
    // the fixture must exceed the mutex name limit
    Assert.Equal(250, file.Length);

    RollingFileAppender appender = new()
    {
      File = file,
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Size,
      MaximumFileSize = "10KB",
      LockingModel = new FileAppender.MinimalLock(),
      ErrorHandler = new Internal.RecordingErrorHandler()
    };

    try
    {
      appender.ActivateOptions();
      appender.DoAppend(new LoggingEvent(new LoggingEventData
      {
        Level = Level.Info,
        Message = "deep",
        LoggerName = "MutexName"
      }));
    }
    finally
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(appender.Close);
    }

    Assert.Contains("deep", File.ReadAllText(file), StringComparison.Ordinal);
  }

  /// <summary>A name that fits is left alone, so no existing deployment's mutex changes.</summary>
  [Fact]
  public void AShortPathKeepsTheNameEarlierVersionsComputed()
    => Assert.Equal("_var_log_app.log_rolling", MutexNameForPath("/var/log/app.log", "_rolling"));

  /// <summary>Under a limit, a long name is hashed below it and stays distinct.</summary>
  [Fact]
  public void ALongPathIsHashedWhereThePlatformHasALimit()
  {
    string deep = "/" + new string('d', 4000) + "/app.log";
    string name = MutexNameForPath(deep, "_rolling", 255);

    Assert.True(name.Length <= 255);
    Assert.EndsWith("_rolling", name, StringComparison.Ordinal);
    // two different paths collapsed onto one mutex
    Assert.NotEqual(name, MutexNameForPath(deep + "x", "_rolling", 255));

    // The defect itself: this threw before the cap existed.
    using Mutex mutex = new(false, name);
    Assert.True(mutex.WaitOne(0));
    mutex.ReleaseMutex();
  }

  /// <summary>
  /// The limit is on encoded bytes, not characters: a name of 104 characters and 304 bytes is
  /// already refused, measured, so counting characters lets one through that cannot be created.
  /// </summary>
  [Fact]
  public void AMultibytePathIsMeasuredInBytes()
  {
    // Well under the limit as characters, well over it as UTF-8.
    string multibyte = "/" + new string('\u4e2d', 200) + "/app.log";
    Assert.True(multibyte.Length < 255, "the point of the fixture is a short-looking name");

    string name = MutexNameForPath(multibyte, "_rolling", 255);

    Assert.True(Encoding.UTF8.GetByteCount(name) <= 255);
    using Mutex mutex = new(false, name);
    Assert.True(mutex.WaitOne(0));
    mutex.ReleaseMutex();
  }

  /// <summary>With no limit, which is Windows, the name is left as earlier versions computed it.</summary>
  [Fact]
  public void ALongPathIsLeftAloneWhereThePlatformHasNoLimit()
  {
    string deep = "/" + new string('d', 4000) + "/app.log";

    Assert.Equal("_" + new string('d', 4000) + "_app.log_rolling",
      MutexNameForPath(deep, "_rolling", null));
  }

  /// <summary>
  /// Which limit the platform gets, expected from this fixture's own check rather than the one
  /// under test. On Windows nothing else would notice a wrong gate.
  /// </summary>
  [Fact]
  public void ThePlatformDecidesWhetherALongNameIsHashed()
  {
    string deep = "/" + new string('d', 4000) + "/app.log";
    string name = MutexNameForPath(deep, "_rolling");

    if (Environment.OSVersion.Platform is PlatformID.Unix or PlatformID.MacOSX)
    {
      Assert.True(name.Length <= 255, "Unix rejects a longer name");
    }
    else
    {
      // Windows has no limit, so the name must be left as earlier versions computed it
      Assert.Equal(deep.Length + "_rolling".Length, name.Length);
    }
  }

  /// <summary>
  /// Outside Windows a plain mutex name is per session, so two services or a service and a cron job
  /// did not exclude each other: the name is global there.
  /// </summary>
  [PlatformFact(TestPlatforms.Unix)]
  public void TheMutexNameIsGlobalOutsideWindows()
  {
    string name = MutexName("/var/log/app.log", "_rolling");

    Assert.Equal(@"Global\_var_log_app.log_rolling", name);
  }

  /// <summary>
  /// The prefix comes on top of a name already at the limit, and the platform still accepts it.
  /// </summary>
  [PlatformFact(TestPlatforms.Unix)]
  public void AGlobalNameAtTheLimitCanBeCreated()
  {
    string name = MutexName("/" + new string('d', 4000) + "/app.log", "_rolling");

    using Mutex mutex = new(false, name);
    Assert.True(mutex.WaitOne(0));
    mutex.ReleaseMutex();
  }

  /// <summary>
  /// The roll lock goes by the same global name: held by another process, the appender writes without
  /// rolling instead of rolling under it.
  /// </summary>
  [Fact]
  public void TheRollLockIsTheGlobalOne()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "rolling.log");
    RollingFileAppender appender = new()
    {
      File = file,
      RollingStyle = RollingFileAppender.RollingMode.Size,
      MaxFileSize = 1,
      MaxSizeRollBackups = 1,
      LockTimeoutMillis = 200,
      Layout = new PatternLayout("%message%newline"),
      ErrorHandler = new RecordingErrorHandler()
    };
    appender.ActivateOptions();

    using (new HeldLock(file, "_rolling"))
    {
      appender.DoAppend(new LoggingEvent(typeof(FileAppenderMutexNameTest), null, "test", Level.Info, "first", null));
      appender.DoAppend(new LoggingEvent(typeof(FileAppenderMutexNameTest), null, "test", Level.Info, "second", null));
    }
    appender.Close();

    Assert.Single(Directory.GetFiles(folder.Path));
  }

  /// <summary>On Windows the name stays as earlier versions computed it: a global one needs a shared ACL.</summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void TheMutexNameIsUnprefixedOnWindows()
    => Assert.Equal("_var_log_app.log_rolling", MutexName("/var/log/app.log", "_rolling"));

  private static string MutexName(string path, string suffix)
    => typeof(FileAppender).Invoke<string>(nameof(MutexName), [path, suffix]);

  private static string MutexNameForPath(string path, string suffix)
    => typeof(FileAppender).Invoke<string>(nameof(MutexNameForPath), [path, suffix]);

  private static string MutexNameForPath(string path, string suffix, int? maxLength)
    => typeof(FileAppender).Invoke<string>(nameof(MutexNameForPath), [path, suffix, maxLength]);
}
