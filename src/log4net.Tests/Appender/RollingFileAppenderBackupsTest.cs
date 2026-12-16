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
using System.Linq;

using log4net.Appender;
using log4net.Layout;
using log4net.Tests.Integration;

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
}
