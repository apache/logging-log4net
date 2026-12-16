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

using Xunit;

using PeanutButter.Utils;

using static log4net.Tests.Appender.Internal.TestFileAppenders;

namespace log4net.Tests.Appender;

/// <summary>
/// A file name with an environment variable, and a second <c>ActivateOptions</c> (#379).
/// </summary>
public sealed class FileReactivationTest : IDisposable
{
  private const string Variable = "LOG4NET_TEST_379";

  /// <summary>Clears the variable the tests set.</summary>
  public void Dispose() => Environment.SetEnvironmentVariable(Variable, null);

  /// <summary>
  /// The roll used to look for the unexpanded name, found nothing and reopened the live file
  /// truncated, so every roll lost the log.
  /// </summary>
  [Fact]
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
    Assert.Contains("audit-web01.log", names);
    Assert.Contains("audit-web01.log.1", names);
    Assert.DoesNotContain(names, m => m.IndexOf("%", StringComparison.Ordinal) >= 0);
    for (int i = 0; i < 10; i++)
    {
      Assert.Contains($"event {i} of the audit log", all, StringComparison.Ordinal);
    }
    Assert.Empty(errors.Messages);
  }

  /// <summary>A variable whose value holds another one names the same file for rolling and writing.</summary>
  [Fact]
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
      Assert.Contains($"nested event {i}", all, StringComparison.Ordinal);
    }
  }

  /// <summary>A variable that expands to a rooted path stays rooted.</summary>
  [Fact]
  public void VariableExpandingToARootedPathIsNotPutUnderTheBaseDirectory()
  {
    using AutoTempFolder folder = new();
    Environment.SetEnvironmentVariable(Variable, folder.Path);
    FileAppender appender = CreateAppender($"%{Variable}%/app.log", new FileAppender.ExclusiveLock());

    appender.ActivateOptions();
    string? file = appender.File;
    appender.DoAppend(CreateEvent("rooted"));
    appender.Close();

    Assert.Equal(Path.Combine(folder.Path, "app.log"), file);
    Assert.Contains("rooted", File.ReadAllText(Path.Combine(folder.Path, "app.log")), StringComparison.Ordinal);
  }

  /// <summary>Each activation used to take the opened name as the base and add the suffix again.</summary>
  [Fact]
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
    Assert.Equal(new[] { "r.log.0" }, names);
    string content = File.ReadAllText(Path.Combine(folder.Path, "r.log.0"));
    Assert.Contains("activation 0", content, StringComparison.Ordinal);
    Assert.Contains("activation 2", content, StringComparison.Ordinal);
  }

  /// <summary>
  /// The locking models kept the mutex named after the old file, so a second process writing the
  /// new file was not kept out; InterProcessLock also reported a programming error.
  /// </summary>
  /// <param name="lockingModel">The locking model, by name.</param>
  [Theory]
  [InlineData("MinimalLock")]
  [InlineData("InterProcessLock")]
  public void SecondActivationMovesTheLockMutexToTheNewFile(string lockingModel)
  {
    Assert.SkipWhen(lockingModel == "MinimalLock" && RuntimeInformation.IsOSPlatform(OSPlatform.Windows),
      "MinimalLock takes no mutex on Windows");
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

    Assert.Equal(new[]
    {
      MutexName(first, string.Empty),
      MutexName(second, string.Empty)
    }, created.Select(m => m.Name).ToArray());
    Assert.True(created[0].Mutex.SafeWaitHandle.IsClosed, "the old file's mutex is released");
    Assert.Empty(((RecordingErrorHandler)appender.ErrorHandler).Messages);
    Assert.Contains("second file", File.ReadAllText(second), StringComparison.Ordinal);
  }

  /// <summary>Each activation created a new rolling mutex and left the old one open.</summary>
  [Fact]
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
    Assert.Equal(new[]
    {
      MutexName(first, "_rolling"),
      MutexName(second, "_rolling")
    }, rolling);
    Assert.True(created.First(m => m.Name == rolling[0]).Mutex.SafeWaitHandle.IsClosed);
  }

  /// <summary>A date roll after an activation with another file renames that file, not the old one.</summary>
  [Fact]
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
    Assert.Equal(new[] { "r.log", "s.log", "s.log.2026-10-04" }, names);
    Assert.Contains("s first day", File.ReadAllText(Path.Combine(folder.Path, "s.log.2026-10-04")), StringComparison.Ordinal);
  }

  /// <summary>
  /// The roll of a second activation used to meet the file of the first still open, which Windows
  /// refuses to rename.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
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

    Assert.Contains("first activation", File.ReadAllText(file + ".1"), StringComparison.Ordinal);
    string content = File.ReadAllText(file);
    Assert.Contains("second activation", content, StringComparison.Ordinal);
    Assert.DoesNotContain("first activation", content, StringComparison.Ordinal);
  }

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
