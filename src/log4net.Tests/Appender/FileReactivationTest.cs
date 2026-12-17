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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

using log4net.Appender;
using log4net.Layout;
using log4net.Tests.Appender.Internal;

using NUnit.Framework;

using PeanutButter.Utils;

using static log4net.Tests.Appender.Internal.TestFileAppenders;

namespace log4net.Tests.Appender;

/// <summary>
/// A file name with an environment variable, and a second <c>ActivateOptions</c> (#379).
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class FileReactivationTest
{
  private const string Variable = "LOG4NET_TEST_379";

  /// <summary>Clears the variable the tests set.</summary>
  [TearDown]
  public void ClearVariable() => Environment.SetEnvironmentVariable(Variable, null);

  /// <summary>
  /// The roll used to look for the unexpanded name, found nothing and reopened the live file
  /// truncated, so every roll lost the log.
  /// </summary>
  [Test]
  public void RollingKeepsEveryEventWithAVariableInTheFileName()
  {
    using AutoTempFolder folder = new();
    Environment.SetEnvironmentVariable(Variable, "web01");
    RecordingErrorHandler errors = new();
    RollingFileAppender appender = new()
    {
      File = Path.Combine(folder.Path, $"audit-%{Variable}%.log"),
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Size,
      MaxFileSize = 100,
      MaxSizeRollBackups = 10,
      ErrorHandler = errors
    };
    appender.ActivateOptions();
    for (int i = 0; i < 10; i++)
    {
      appender.DoAppend(CreateEvent($"event {i} of the audit log"));
    }
    appender.Close();

    string[] names = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!];
    string all = string.Concat(Directory.GetFiles(folder.Path).Select(File.ReadAllText));
    Assert.That(names, Does.Contain("audit-web01.log").And.Contain("audit-web01.log.1"));
    Assert.That(names, Has.None.Contains("%"));
    for (int i = 0; i < 10; i++)
    {
      Assert.That(all, Does.Contain($"event {i} of the audit log"));
    }
    Assert.That(errors.Messages, Is.Empty);
  }

  /// <summary>A variable whose value holds another one names the same file for rolling and writing.</summary>
  [Test]
  public void RollingKeepsEveryEventWithANestedVariable()
  {
    using AutoTempFolder folder = new();
    Environment.SetEnvironmentVariable(Variable, $"%{Variable}_INNER%");
    Environment.SetEnvironmentVariable(Variable + "_INNER", "inner");
    try
    {
      RollingFileAppender appender = new()
      {
        File = Path.Combine(folder.Path, $"app-%{Variable}%.log"),
        Layout = new PatternLayout("%message%newline"),
        RollingStyle = RollingFileAppender.RollingMode.Size,
        MaxFileSize = 60,
        MaxSizeRollBackups = 10
      };
      appender.ActivateOptions();
      for (int i = 0; i < 8; i++)
      {
        appender.DoAppend(CreateEvent($"nested event {i}"));
      }
      appender.Close();
    }
    finally
    {
      Environment.SetEnvironmentVariable(Variable + "_INNER", null);
    }

    string all = string.Concat(Directory.GetFiles(folder.Path).Select(File.ReadAllText));
    for (int i = 0; i < 8; i++)
    {
      Assert.That(all, Does.Contain($"nested event {i}"));
    }
  }

  /// <summary>A variable that expands to a rooted path stays rooted.</summary>
  [Test]
  public void VariableExpandingToARootedPathIsNotPutUnderTheBaseDirectory()
  {
    using AutoTempFolder folder = new();
    Environment.SetEnvironmentVariable(Variable, folder.Path);
    FileAppender appender = CreateAppender($"%{Variable}%/app.log", new FileAppender.ExclusiveLock());

    appender.ActivateOptions();
    string? file = appender.File;
    appender.DoAppend(CreateEvent("rooted"));
    appender.Close();

    Assert.That(file, Is.EqualTo(Path.Combine(folder.Path, "app.log")));
    Assert.That(File.ReadAllText(Path.Combine(folder.Path, "app.log")), Does.Contain("rooted"));
  }

  /// <summary>Each activation used to take the opened name as the base and add the suffix again.</summary>
  [Test]
  public void SecondActivationKeepsTheRollingFileName()
  {
    using AutoTempFolder folder = new();
    RollingFileAppender appender = new()
    {
      File = Path.Combine(folder.Path, "r.log"),
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Size,
      StaticLogFileName = false,
      CountDirection = 1
    };
    for (int i = 0; i < 3; i++)
    {
      appender.ActivateOptions();
      appender.DoAppend(CreateEvent($"activation {i}"));
    }
    appender.Close();

    string[] names = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!];
    Assert.That(names, Is.EqualTo(new[] { "r.log.0" }));
    Assert.That(File.ReadAllText(Path.Combine(folder.Path, "r.log.0")),
      Does.Contain("activation 0").And.Contain("activation 2"));
  }

  /// <summary>
  /// The locking models kept the mutex named after the old file, so a second process writing the
  /// new file was not kept out; InterProcessLock also reported a programming error.
  /// </summary>
  /// <param name="lockingModel">The locking model, by name.</param>
  [TestCase("MinimalLock")]
  [TestCase("InterProcessLock")]
  public void SecondActivationMovesTheLockMutexToTheNewFile(string lockingModel)
  {
    if (lockingModel == "MinimalLock" && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
    {
      Assert.Ignore("MinimalLock takes no mutex on Windows");
    }
    using AutoTempFolder folder = new();
    string first = Path.Combine(folder.Path, "a.log");
    string second = Path.Combine(folder.Path, "b.log");
    FileAppender appender = CreateAppender(first, lockingModel == "MinimalLock"
      ? new FileAppender.MinimalLock()
      : new FileAppender.InterProcessLock());

    List<(string Name, Mutex Mutex)> created = RecordMutexes(() =>
    {
      appender.ActivateOptions();
      appender.ActivateOptions();
      appender.File = second;
      appender.ActivateOptions();
      appender.DoAppend(CreateEvent("second file"));
      appender.Close();
    });

    Assert.That(created.Select(m => m.Name).ToArray(), Is.EqualTo(new[]
    {
      MutexName(first, string.Empty),
      MutexName(second, string.Empty)
    }));
    Assert.That(created[0].Mutex.SafeWaitHandle.IsClosed, Is.True, "the old file's mutex is released");
    Assert.That(((RecordingErrorHandler)appender.ErrorHandler).Messages, Is.Empty);
    Assert.That(File.ReadAllText(second), Does.Contain("second file"));
  }

  /// <summary>Each activation created a new rolling mutex and left the old one open.</summary>
  [Test]
  public void SecondActivationReusesOrReplacesTheRollingMutex()
  {
    using AutoTempFolder folder = new();
    string first = Path.Combine(folder.Path, "r.log");
    string second = Path.Combine(folder.Path, "s.log");
    RollingFileAppender appender = new()
    {
      File = first,
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Size
    };

    List<(string Name, Mutex Mutex)> created = RecordMutexes(() =>
    {
      appender.ActivateOptions();
      appender.ActivateOptions();
      appender.File = second;
      appender.ActivateOptions();
      appender.Close();
    });

    string[] rolling = [.. created.Select(m => m.Name).Where(n => n.EndsWith("_rolling", StringComparison.Ordinal))];
    Assert.That(rolling, Is.EqualTo(new[]
    {
      MutexName(first, "_rolling"),
      MutexName(second, "_rolling")
    }));
    Assert.That(created.First(m => m.Name == rolling[0]).Mutex.SafeWaitHandle.IsClosed, Is.True);
  }

  /// <summary>A date roll after an activation with another file renames that file, not the old one.</summary>
  [Test]
  public void DateRollAfterSecondActivationNamesTheNewFile()
  {
    using AutoTempFolder folder = new();
    Integration.MockDateTime clock = new(new(2026, 10, 4, 9, 0, 0));
    RollingFileAppender appender = new()
    {
      File = Path.Combine(folder.Path, "r.log"),
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Date,
      DatePattern = ".yyyy-MM-dd",
      DateTimeStrategy = clock
    };
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("r first day"));
    appender.File = Path.Combine(folder.Path, "s.log");
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("s first day"));
    clock.Now = new(2026, 10, 5, 9, 0, 0);
    appender.DoAppend(CreateEvent("s second day"));
    appender.Close();

    string[] names = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!];
    Assert.That(names, Is.EqualTo(new[] { "r.log", "s.log", "s.log.2026-10-04" }));
    Assert.That(File.ReadAllText(Path.Combine(folder.Path, "s.log.2026-10-04")), Does.Contain("s first day"));
  }

  /// <summary>A date roll after an activation with another date pattern used the old pattern.</summary>
  [Test]
  public void DateRollAfterSecondActivationUsesTheNewDatePattern()
  {
    using AutoTempFolder folder = new();
    Integration.MockDateTime clock = new(new(2026, 10, 4, 9, 0, 0));
    string file = Path.Combine(folder.Path, "r.log");
    RollingFileAppender appender = CreateDateRollingAppender(file, clock);
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("first day"));
    File.SetLastWriteTime(file, clock.Now);
    appender.DatePattern = ".yyyyMMdd";
    appender.ActivateOptions();
    clock.Now = new(2026, 10, 5, 9, 0, 0);
    appender.DoAppend(CreateEvent("second day"));
    appender.Close();

    string[] names = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!];
    Assert.That(names, Is.EqualTo(new[] { "r.log", "r.log.20261004" }));
    Assert.That(File.ReadAllText(file + ".20261004"), Does.Contain("first day"));
  }

  /// <summary>
  /// When the day changes without an event, a second activation archives the file under the day it was written.
  /// </summary>
  [Test]
  public void SecondActivationOnTheNextDayArchivesTheFileUnderItsOwnDay()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "r.log");
    Integration.MockDateTime clock = new(new(2026, 10, 4, 9, 0, 0));
    RollingFileAppender appender = CreateDateRollingAppender(file, clock);
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("first day"));
    File.SetLastWriteTime(file, clock.Now);
    clock.Now = new(2026, 10, 5, 9, 0, 0);
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("second day"));
    appender.Close();

    string[] names = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!];
    Assert.That(names, Is.EqualTo(new[] { "r.log", "r.log.2026-10-04" }));
    Assert.That(File.ReadAllText(file + ".2026-10-04"), Does.Contain("first day"));
    Assert.That(File.ReadAllText(file), Does.Contain("second day"));
  }

  /// <summary>
  /// The roll of a second activation used to meet the file of the first still open, which Windows
  /// refuses to rename.
  /// </summary>
  [Test]
  [Platform("Win")]
  public void SecondActivationRollsTheFileOfTheFirst()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "r.log");
    RollingFileAppender appender = new()
    {
      File = file,
      Layout = new PatternLayout("%message%newline"),
      RollingStyle = RollingFileAppender.RollingMode.Once,
      MaxSizeRollBackups = 1
    };
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("first activation"));
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent("second activation"));
    appender.Close();

    Assert.That(File.ReadAllText(file + ".1"), Does.Contain("first activation"));
    Assert.That(File.ReadAllText(file), Does.Contain("second activation").And.Not.Contain("first activation"));
  }

  /// <summary>With the file closed between events, so that a test can set its write time to the mocked day.</summary>
  private static RollingFileAppender CreateDateRollingAppender(string file, RollingFileAppender.IDateTime clock) => new()
  {
    File = file,
    Layout = new PatternLayout("%message%newline"),
    LockingModel = new FileAppender.MinimalLock(),
    RollingStyle = RollingFileAppender.RollingMode.Date,
    DateTimeStrategy = clock
  };

  private static string MutexName(string path, string suffix)
    => typeof(FileAppender).Invoke<string>(nameof(MutexName), [path, suffix]);

  private static List<(string Name, Mutex Mutex)> RecordMutexes(Action action)
  {
    List<(string Name, Mutex Mutex)> created = [];
    Func<string, Mutex> original = typeof(FileAppender).GetFieldValue<Func<string, Mutex>>("_mutexFactory");
    typeof(FileAppender).SetFieldValue("_mutexFactory", new Func<string, Mutex>(name =>
    {
      Mutex mutex = original(name);
      created.Add((name, mutex));
      return mutex;
    }));
    try
    {
      action();
    }
    finally
    {
      typeof(FileAppender).SetFieldValue("_mutexFactory", original);
    }
    return created;
  }
}
