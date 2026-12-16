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
using log4net.Core;
using log4net.Layout;
using log4net.Util;

using Xunit;

using PeanutButter.Utils;

namespace log4net.Tests.Appender;

/// <summary>
/// What <see cref="RollingFileAppender"/> does when a static name and a short date pattern name
/// dated files like numbered backups, see #335.
/// </summary>
public sealed class RollingFileAppenderShortDatePatternTest
{
  /// <summary>
  /// With a static name, .dd names the file of the 10th like backup 10, so the appender is
  /// reported and uses the dated name instead, with its backups numbered after the date.
  /// </summary>
  [Fact]
  public void ShortDatePatternUsesDatedFileName()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "log.txt");
    RollingFileAppender appender = CreateShortDatePatternAppender(file, ".dd", 10, -1);
    appender.MaxFileSize = 100;
    List<string> messages = ActivateCapturingInternalMessages(appender);
    try
    {
      Assert.Single(messages, m => m.IndexOf("DatePattern [.dd]", StringComparison.Ordinal) >= 0);
      for (int i = 0; i < 5; i++)
      {
        appender.DoAppend(CreateEvent(new string('a', 200)));
      }
    }
    finally
    {
      appender.Close();
    }

    string[] files = Directory.GetFiles(folder.Path);
    Assert.DoesNotContain(file, files);
    Assert.Contains(file + ".04", files);
    Assert.Contains(file + ".04.1", files);
  }

  /// <summary>
  /// Only a date that a backup name can reach is a collision: counting down to 5 never writes .10,
  /// a non-static name keeps its backups apart from the dated files, and five or more digits
  /// never count as a backup.
  /// </summary>
  [Theory]
  [InlineData(".d", true, 5, -1, true)]
  [InlineData(".dd", true, 5, 1, true)]
  [InlineData(".dd", true, 5, -1, false)]
  [InlineData(".dd", true, 10, -1, true)]
  [InlineData(".dd", true, -1, -1, true)]
  [InlineData(".dd", false, 10, -1, false)]
  [InlineData(".yyyyMMdd", true, 10, 1, false)]
  [InlineData(".yyyy-MM-dd", true, 10, -1, false)]
  public void ShortDatePatternIsReportedOnlyWhenBackupsCollide(string datePattern,
    bool staticLogFileName, int maxSizeRollBackups, int countDirection, bool reported)
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "log.txt");
    RollingFileAppender appender = CreateShortDatePatternAppender(file, datePattern,
      maxSizeRollBackups, countDirection, staticLogFileName);
    List<string> messages = ActivateCapturingInternalMessages(appender);
    appender.Close();

    Assert.Equal(reported ? 1 : 0,
      messages.Count(m => m.IndexOf("names dated files like numbered backups", StringComparison.Ordinal) >= 0));
  }

  /// <summary>
  /// Date rolling that appends makes no numbered backups, so there is nothing to collide with.
  /// </summary>
  [Fact]
  public void DateRollingWithAppendIsNotReported()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "log.txt");
    RollingFileAppender appender = CreateShortDatePatternAppender(file, ".d", 10, -1,
      rollingStyle: RollingFileAppender.RollingMode.Date);
    List<string> messages = ActivateCapturingInternalMessages(appender);
    appender.Close();

    Assert.Empty(messages);
  }

  /// <summary>
  /// Date rolling without appending rolls the existing file to .1 at startup, which with .d is the
  /// name of the file of the 1st, so the appender leaves it alone and opens the dated file.
  /// </summary>
  [Fact]
  public void ShortDatePatternRestartWithoutAppendKeepsExistingFile()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "log.txt");
    File.WriteAllText(file, "previous run");
    // the same period as the mocked clock, so the start-up does not roll by date
    File.SetLastWriteTime(file, _mockedNow);
    RollingFileAppender appender = CreateShortDatePatternAppender(file, ".d", 3, -1,
      rollingStyle: RollingFileAppender.RollingMode.Date, appendToFile: false);
    List<string> messages = ActivateCapturingInternalMessages(appender);
    appender.Close();

    Assert.Single(messages, m => m.IndexOf("DatePattern [.d]", StringComparison.Ordinal) >= 0);
    Assert.Equivalent(new[] { file, file + ".4" }, Directory.GetFiles(folder.Path), strict: true);
    Assert.Equal("previous run", File.ReadAllText(file));
  }

  /// <summary>
  /// With a dated name and .d, the files of the 11th start with the name of the file of the 1st
  /// and must not count as its backups.
  /// </summary>
  [Fact]
  public void DatedNameCountsOnlyItsOwnBackups()
  {
    RollingFileAppender appender = CreateShortDatePatternAppender("log.txt", ".d", 5, 1,
      staticLogFileName: false);
    appender.DateTimeStrategy = new Integration.MockDateTime(new(2026, 10, 1));
    appender.InitializeRollBackups("log.txt",
      ["log.txt.1", "log.txt.1.2", "log.txt.11", "log.txt.11.7"]);

    Assert.Equal(2, appender.CurrentSizeRollBackups);
  }

  private static readonly DateTime _mockedNow = new(2026, 10, 4, 9, 0, 0);

  private static RollingFileAppender CreateShortDatePatternAppender(string file,
    string datePattern, int maxSizeRollBackups, int countDirection, bool staticLogFileName = true,
    RollingFileAppender.RollingMode rollingStyle = RollingFileAppender.RollingMode.Composite,
    bool appendToFile = true) => new()
  {
    File = file,
    Layout = new PatternLayout("%message%newline"),
    RollingStyle = rollingStyle,
    DatePattern = datePattern,
    StaticLogFileName = staticLogFileName,
    MaxSizeRollBackups = maxSizeRollBackups,
    CountDirection = countDirection,
    AppendToFile = appendToFile,
    DateTimeStrategy = new Integration.MockDateTime(_mockedNow)
  };

  private static List<string> ActivateCapturingInternalMessages(RollingFileAppender appender)
  {
    List<LogLog> messages = [];
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      appender.ActivateOptions();
    });
    return messages.ConvertAll(m => m.Message);
  }

  private static LoggingEvent CreateEvent(string message) => new(new LoggingEventData
  {
    Level = Level.Info,
    Message = message,
    LoggerName = "ShortDatePattern"
  });
}
