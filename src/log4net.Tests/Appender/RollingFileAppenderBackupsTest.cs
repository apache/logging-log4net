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

using log4net.Appender;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using log4net.Tests.Integration;
using log4net.Util;

using NUnit.Framework;

using PeanutButter.Utils;

using static log4net.Appender.RollingFileAppender;
using static log4net.Tests.Appender.Internal.TestFileAppenders;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests that <see cref="RollingFileAppender"/> finds its numbered files again after a restart and
/// keeps the ones that are within the limit.
/// </summary>
[TestFixture]
public sealed class RollingFileAppenderBackupsTest
{
  private static readonly DateTime _dayOne = new(2026, 11, 30, 10, 0, 0);

  /// <summary>
  /// Every negative limit means no deletions, not only -1.
  /// </summary>
  [TestCase(-1)]
  [TestCase(-2)]
  [TestCase(int.MinValue)]
  public void ANegativeLimitKeepsTheBackupsAcrossARestart(int maxSizeRollBackups)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = RollingMode.Size;
      appender.MaxSizeRollBackups = maxSizeRollBackups;
    }

    Run(Configure, "first", "second");
    Run(Configure, "third");

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// A start that does not append uses the next number and leaves the newest file of the last run.
  /// </summary>
  [TestCase(RollingMode.Once, 0)]
  [TestCase(RollingMode.Once, 1)]
  [TestCase(RollingMode.Size, 1)]
  public void AStartWithoutAppendKeepsTheNewestNumberedFile(RollingMode rollingStyle, int countDirection)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = rollingStyle;
      appender.AppendToFile = false;
      appender.StaticLogFileName = false;
      appender.CountDirection = countDirection;
      appender.MaxSizeRollBackups = -1;
    }

    Run(Configure, "first");
    Run(Configure, "second");

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.log.0", "app.log.1" }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second" }));
  }

  /// <summary>
  /// The limit still deletes the oldest numbered file at such a start.
  /// </summary>
  [Test]
  public void StartsWithoutAppendKeepTheLimit()
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = RollingMode.Once;
      appender.StaticLogFileName = false;
      appender.CountDirection = 1;
      appender.MaxSizeRollBackups = 3;
    }

    foreach (string run in new[] { "run 1", "run 2", "run 3", "run 4", "run 5", "run 6" })
    {
      Run(Configure, run);
    }

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.log.2", "app.log.3", "app.log.4", "app.log.5" }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "run 3", "run 4", "run 5", "run 6" }));
  }

  /// <summary>
  /// A file that the start renames is counted by the rename, so the limit holds at the next roll.
  /// </summary>
  [TestCase(1, true, "app.log.2")]
  [TestCase(-1, true, "app.log.1")]
  [TestCase(-1, false, "app.log.1")]
  public void AStartWithoutAppendCountsARenamedFileOnce(
    int countDirection, bool staticLogFileName, string expectedBackup)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = RollingMode.Size;
      appender.AppendToFile = false;
      appender.StaticLogFileName = staticLogFileName;
      appender.CountDirection = countDirection;
      appender.MaxSizeRollBackups = 1;
    }

    Run(Configure, "first");
    Run(Configure, "second", "third");

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.log", expectedBackup }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "second", "third" }));
  }

  /// <summary>
  /// Without backups a numbered file keeps its number and is truncated, as a static one is.
  /// </summary>
  [TestCase(1, true, "app.0.log")]
  [TestCase(0, false, "app.log.0")]
  [TestCase(1, false, "app.log.0")]
  public void ZeroBackupsKeepOneNumberedFile(int countDirection, bool preserveExtension, string expectedFile)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = RollingMode.Size;
      appender.StaticLogFileName = false;
      appender.CountDirection = countDirection;
      appender.PreserveLogFileNameExtension = preserveExtension;
      appender.MaxSizeRollBackups = 0;
    }

    Run(Configure, "first", "second", "third");
    Run(Configure, "fourth", "fifth");

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { expectedFile }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "fifth" }));
  }

  /// <summary>
  /// A negative limit keeps every numbered file, also across a restart.
  /// </summary>
  [Test]
  public void ANegativeLimitKeepsEveryNumberedFile()
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = RollingMode.Size;
      appender.StaticLogFileName = false;
      appender.CountDirection = 1;
      appender.MaxSizeRollBackups = -1;
    }

    Run(Configure, "first", "second");
    Run(Configure, "third");

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.log.0", "app.log.1", "app.log.2" }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// A file without extension has its backup number at the end, also with the extension preserved.
  /// </summary>
  [TestCase(RollingMode.Size, true, "yyyyMMdd")]
  [TestCase(RollingMode.Composite, false, "yyyyMMdd")]
  public void ARestartFindsTheBackupsOfAFileWithoutExtension(
    RollingMode rollingStyle, bool staticLogFileName, string datePattern)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app");
      appender.PreserveLogFileNameExtension = true;
      appender.RollingStyle = rollingStyle;
      appender.StaticLogFileName = staticLogFileName;
      appender.DatePattern = datePattern;
      appender.MaxSizeRollBackups = -1;
    }

    Run(Configure, "first", "second");
    Run(Configure, "third");

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// A name that is only an extension or a number, such as <c>.1.log</c> or <c>.1</c>, has its backup number in front.
  /// </summary>
  [TestCase("", RollingMode.Size, false, false, 1)]
  [TestCase(".log", RollingMode.Size, true, true, -1)]
  [TestCase("", RollingMode.Composite, false, true, -1)]
  public void ARestartFindsTheBackupsOfANameThatStartsWithTheNumber(
    string name, RollingMode rollingStyle, bool staticLogFileName, bool preserveExtension, int countDirection)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = folder.Path + Path.DirectorySeparatorChar + name;
      appender.PreserveLogFileNameExtension = preserveExtension;
      appender.RollingStyle = rollingStyle;
      appender.StaticLogFileName = staticLogFileName;
      appender.CountDirection = countDirection;
      appender.MaxSizeRollBackups = -1;
    }

    Run(Configure, "first", "second");
    Run(Configure, "third");

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// Counting up, the oldest numbered file of a file without extension is deleted at the limit.
  /// </summary>
  [Test]
  public void CountingUpKeepsTheLimitForAFileWithoutExtension()
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app");
      appender.PreserveLogFileNameExtension = true;
      appender.RollingStyle = RollingMode.Size;
      appender.StaticLogFileName = false;
      appender.CountDirection = 1;
      appender.MaxSizeRollBackups = 2;
    }

    Run(Configure, "first", "second", "third", "fourth", "fifth", "sixth");

    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.3", "app.4", "app.5" }));
  }

  /// <summary>
  /// With a static name the date of an archived backup is not its extension.
  /// </summary>
  [TestCase(new[] { "app", "app.1", "app.2" }, 2)]
  [TestCase(new[] { "app", "app.1.2026-10-03" }, 0)]
  public void TheScanReadsTheNumbersOfAFileWithoutExtension(string[] files, int expectedBackups)
  {
    RollingFileAppender appender = new()
    {
      PreserveLogFileNameExtension = true,
      RollingStyle = RollingMode.Composite,
      MaxSizeRollBackups = -1,
      DateTimeStrategy = new MockDateTime(_dayOne)
    };

    appender.InitializeRollBackups("app", files);

    Assert.That(appender.CurrentSizeRollBackups, Is.EqualTo(expectedBackups));
  }

  /// <summary>
  /// A date pattern with a directory separator puts the backups in a subdirectory.
  /// </summary>
  [TestCase("", "yyyy/MM/dd", -1, false)]
  [TestCase("", "yyyy-MM'/'dd'.log'", 1, false)]
  [TestCase("", "yyyy-MM'/'dd'.log'", -1, false)]
  [TestCase("app.log", "yyyy-MM'/'dd", -1, true)]
  [TestCase("app", "yyyy-MM'/'dd'.log'", -1, false)]
  public void ARestartKeepsTheBackupsInADatedDirectory(
    string baseName, string datePattern, int countDirection, bool preserveExtension)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = folder.Path + Path.DirectorySeparatorChar + baseName;
      appender.RollingStyle = RollingMode.Composite;
      appender.StaticLogFileName = false;
      appender.DatePattern = datePattern;
      appender.CountDirection = countDirection;
      appender.PreserveLogFileNameExtension = preserveExtension;
      appender.MaxSizeRollBackups = -1;
    }

    Run(Configure, "first", "second");
    Run(Configure, "third");

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// A name without a date has its backups beside the base file, whatever the date pattern holds.
  /// </summary>
  [TestCase(RollingMode.Size, false)]
  [TestCase(RollingMode.Composite, true)]
  [NonParallelizable]
  public void ARestartKeepsTheBackupsOfANameWithoutADate(RollingMode rollingStyle, bool staticLogFileName)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = rollingStyle;
      appender.StaticLogFileName = staticLogFileName;
      appender.DatePattern = "yyyy-MM'/'dd";
      appender.CountDirection = 1;
      appender.MaxSizeRollBackups = -1;
    }

    // The static name with such a pattern is reported, see ADirectoryInTheDatePatternOfAStaticNameIsReported.
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      Run(Configure, "first", "second");
      SetLastWriteTimes(folder.Path, _dayOne);
      Run(Configure, "third");
    });

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "first", "second", "third" }));
  }

  /// <summary>
  /// The appender does not create the directory of a dated archive, so a static name with one is reported.
  /// </summary>
  [TestCase(RollingMode.Size, true, "yyyy-MM'/'dd", 0)]
  [TestCase(RollingMode.Composite, true, "yyyy-MM-dd", 0)]
  [TestCase(RollingMode.Composite, true, "yyyy-MM'/'dd", 1)]
  [TestCase(RollingMode.Composite, false, "yyyy-MM'/'dd", 0)]
  [NonParallelizable]
  public void ADirectoryInTheDatePatternOfAStaticNameIsReported(
    RollingMode rollingStyle, bool staticLogFileName, string datePattern, int expectedWarnings)
  {
    using AutoTempFolder folder = new();
    void Configure(RollingFileAppender appender)
    {
      appender.File = Path.Combine(folder.Path, "app.log");
      appender.RollingStyle = rollingStyle;
      appender.StaticLogFileName = staticLogFileName;
      appender.DatePattern = datePattern;
    }

    List<LogLog> messages = [];
    using (new LogLog.LogReceivedAdapter(messages))
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(() => Run(Configure, "first"));
    }

    Assert.That(messages.Select(message => message.Message),
      Has.Exactly(expectedWarnings).Contains("contains a directory, which the appender does not create"));
  }

  /// <summary>
  /// For a dated name the dated test decides alone: it counts what the name test counted before.
  /// </summary>
  [TestCase(false, "app", "yyyyMMdd", "app20261130.7", 7)]
  [TestCase(false, "app", "yyyyMMdd", "app20261129.7", 0)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "app.log.1", 0)]
  [TestCase(true, "app.log", ".yyyy-MM-dd", "app.2026-11-30.2.log", 2)]
  [TestCase(true, "app.log", ".yyyy-MM-dd", "app.log.2026-11-30.7", 0)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "app.log.2026-11-30.7", 7)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "APP.LOG.2026-11-30.6", 6)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "app.log.2026-11-29.7", 0)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "app2.log.2026-11-30.5", 0)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "xapp.log.2026-11-30.5", 0)]
  [TestCase(false, "app.log", ".yyyy-MM-dd", "app.log.bak.2026-11-30.4", 0)]
  [TestCase(false, "app.log", "yyyy-MM-dd'.log'", "app.log2026-11-30.log.7", 7)]
  public void TheScanOfADatedNameCountsOnlyItsOwnBackups(
    bool preserveExtension, string baseFile, string datePattern, string file, int expectedBackups)
  {
    RollingFileAppender appender = new()
    {
      PreserveLogFileNameExtension = preserveExtension,
      RollingStyle = RollingMode.Composite,
      StaticLogFileName = false,
      DatePattern = datePattern,
      MaxSizeRollBackups = -1,
      DateTimeStrategy = new MockDateTime(_dayOne)
    };

    appender.InitializeRollBackups(baseFile, [file]);

    Assert.That(appender.CurrentSizeRollBackups, Is.EqualTo(expectedBackups));
  }

  /// <summary>
  /// A dated directory that cannot be searched costs a warning. The open that fails next is still reported.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void ADatedDirectoryThatCannotBeSearchedDoesNotFailTheActivation()
  {
    using AutoTempFolder folder = new();
    RecordingErrorHandler errors = new();
    RollingFileAppender appender = new()
    {
      File = Path.Combine(folder.Path, "app.log"),
      RollingStyle = RollingMode.Composite,
      StaticLogFileName = false,
      // No platform accepts a NUL in a path.
      DatePattern = "yyyy-MM'/" + (char)0 + "'dd",
      ErrorHandler = errors,
      Layout = new PatternLayout("%message%newline")
    };
    List<LogLog> messages = [];
    using (new LogLog.LogReceivedAdapter(messages))
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(() => Assert.That(appender.ActivateOptions, Throws.Nothing));
    }
    appender.Close();

    Assert.That(messages.Select(message => message.Message),
      Has.One.StartsWith("Cannot search the dated directory for backups of "));
    Assert.That(errors.Messages, Is.Not.Empty);
  }

  /// <summary>
  /// A backup the date roll could not rename keeps its number, so the next size rolls count it.
  /// </summary>
  [TestCase(1, 1, 1)]
  [TestCase(1, 1, 2)]
  [TestCase(1, 2, 1)]
  [TestCase(-1, 1, 1)]
  public void ABackupTheDateRollCouldNotMoveSurvivesTheNextSizeRolls(int countDirection, int firstHeld, int heldCount)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "app.log");
    MockDateTime clock = new(_dayOne);
    RecordingErrorHandler errors = new();
    RollingFileAppender appender = new()
    {
      File = file,
      RollingStyle = RollingMode.Composite,
      CountDirection = countDirection,
      MaxFileSize = 1,
      MaxSizeRollBackups = 10,
      DateTimeStrategy = clock,
      ErrorHandler = errors,
      Layout = new PatternLayout("%message%newline")
    };
    appender.ActivateOptions();
    Log(appender, "event 1", "event 2", "event 3");

    // File.Move refuses an existing target, and the appender's delete skips a directory.
    string[] blocked = [.. Enumerable.Range(firstHeld, heldCount).Select(number => $"{file}.2026-11-30.{number}")];
    Array.ForEach(blocked, path => Directory.CreateDirectory(path));
    clock.Now = _dayOne.AddDays(1);
    Log(appender, "event 4");
    Array.ForEach(blocked, Directory.Delete);
    Log(appender, "event 5", "event 6");
    appender.Close();

    Assert.That(errors.Messages, Has.Count.EqualTo(heldCount), "the date roll must fail for each held backup");
    Assert.That(Events(folder.Path),
      Is.EqualTo(new[] { "event 1", "event 2", "event 3", "event 4", "event 5", "event 6" }));
  }

  /// <summary>
  /// The same at a start in a later period, which rolls the files of the last run.
  /// </summary>
  [Test]
  public void ABackupTheStartupRollCouldNotMoveSurvivesTheNextSizeRoll()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "app.log");
    RecordingErrorHandler errors = new();
    MockDateTime clock = new(_dayOne);
    void Configure(RollingFileAppender appender)
    {
      appender.File = file;
      appender.RollingStyle = RollingMode.Composite;
      appender.MaxSizeRollBackups = 10;
      appender.DateTimeStrategy = clock;
      appender.ErrorHandler = errors;
    }

    Run(Configure, "event 1", "event 2");
    SetLastWriteTimes(folder.Path, _dayOne);
    Directory.CreateDirectory(file + ".2026-11-30.1");
    clock.Now = _dayOne.AddDays(1);
    Run(Configure, "event 3", "event 4");

    Assert.That(errors.Messages, Has.Count.EqualTo(1), "the startup roll must fail for the held backup");
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "event 1", "event 2", "event 3", "event 4" }));
  }

  /// <summary>
  /// A rename that works only at the retry counts its backup once, so the limit deletes the oldest one.
  /// </summary>
  [Test]
  public void ARetriedRenameCountsItsBackupOnce()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "app.log");
    RecordingErrorHandler errors = new();
    RollingFileAppender appender = new()
    {
      File = file,
      RollingStyle = RollingMode.Size,
      CountDirection = 1,
      MaxFileSize = 1,
      MaxSizeRollBackups = 2,
      ErrorHandler = errors,
      Layout = new PatternLayout("%message%newline")
    };
    appender.ActivateOptions();
    Log(appender, "event 1", "event 2");

    // File.Move refuses an existing target, and the appender's delete skips a directory.
    Directory.CreateDirectory(file + ".2");
    Log(appender, "event 3");
    Directory.Delete(file + ".2");
    Log(appender, "event 4", "event 5");
    appender.Close();

    Assert.That(errors.Messages, Has.Count.EqualTo(1), "the rename must fail once");
    Assert.That(FileNames(folder.Path), Is.EqualTo(new[] { "app.log", "app.log.2", "app.log.3" }));
    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "event 2", "event 3", "event 4", "event 5" }));
  }

  /// <summary>
  /// Counting up without a limit deletes nothing, also not a higher number that the appender has not counted.
  /// </summary>
  [Test]
  public void ANegativeLimitDeletesNoHigherNumber()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "app.log");
    RollingFileAppender appender = new()
    {
      File = file,
      RollingStyle = RollingMode.Size,
      CountDirection = 1,
      MaxFileSize = 1,
      MaxSizeRollBackups = -1,
      Layout = new PatternLayout("%message%newline")
    };
    appender.ActivateOptions();
    Log(appender, "event 1");
    File.WriteAllText(file + ".2", "not counted" + Environment.NewLine);
    Log(appender, "event 2");
    appender.Close();

    Assert.That(Events(folder.Path), Is.EqualTo(new[] { "event 1", "event 2", "not counted" }));
  }

  /// <summary>
  /// One run of an application: every event after the first in a file rolls it.
  /// </summary>
  private static void Run(Action<RollingFileAppender> configure, params string[] messages)
  {
    RollingFileAppender appender = new()
    {
      MaxFileSize = 1,
      DateTimeStrategy = new MockDateTime(_dayOne),
      Layout = new PatternLayout("%message%newline")
    };
    configure(appender);
    appender.ActivateOptions();
    Log(appender, messages);
    appender.Close();
  }

  private static void Log(RollingFileAppender appender, params string[] messages)
    => Array.ForEach(messages, message => appender.DoAppend(CreateEvent(message)));

  /// <summary>
  /// Every line of every file below <paramref name="folder"/>, sorted.
  /// </summary>
  private static string[] Events(string folder)
    => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
      .SelectMany(File.ReadAllLines)
      .OrderBy(line => line, StringComparer.Ordinal)];

  private static string[] FileNames(string folder)
    => [.. Directory.GetFiles(folder)
      .Select(path => Path.GetFileName(path))
      .OrderBy(name => name, StringComparer.Ordinal)];

  /// <summary>
  /// A start compares the write time of the file with the clock, so the file gets the mocked date.
  /// </summary>
  private static void SetLastWriteTimes(string folder, DateTime time)
    => Array.ForEach(Directory.GetFiles(folder), path => File.SetLastWriteTime(path, time));
}
