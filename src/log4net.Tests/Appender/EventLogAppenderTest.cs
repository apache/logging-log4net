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

// netstandard doesn't support EventLog
#if NET462_OR_GREATER

using System.Diagnostics;

using log4net.Appender;
using log4net.Core;

using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Used for internal unit testing the <see cref="EventLogAppender"/> class.
/// </summary>
/// <remarks>
/// Used for internal unit testing the <see cref="EventLogAppender"/> class.
/// </remarks>
public sealed class EventLogAppenderTest
{
  /// <summary>
  /// Verifies that for each event log level, the correct system
  /// event log enumeration is returned
  /// </summary>
  [Fact]
  public void TestGetEntryTypeForExistingApplicationName()
  {
    EventLogAppender eventAppender = new() { ApplicationName = "Winlogon" };
    eventAppender.ActivateOptions();

    Assert.Equal(EventLogEntryType.Information,
      eventAppender.GetEntryType(Level.All));

    Assert.Equal(EventLogEntryType.Information,
      eventAppender.GetEntryType(Level.Debug));

    Assert.Equal(EventLogEntryType.Information,
      eventAppender.GetEntryType(Level.Info));

    Assert.Equal(EventLogEntryType.Warning,
      eventAppender.GetEntryType(Level.Warn));

    Assert.Equal(EventLogEntryType.Error,
      eventAppender.GetEntryType(Level.Error));

    Assert.Equal(EventLogEntryType.Error,
      eventAppender.GetEntryType(Level.Fatal));

    Assert.Equal(EventLogEntryType.Error,
      eventAppender.GetEntryType(Level.Off));
  }

  /// <summary>
  /// ActivateOption tries to create an event source if it doesn't exist but this is going to fail on more modern Windows versions unless the code is run with local administrator privileges.
  /// </summary>
  [Fact(Skip = "seems to require administrator privileges or a specific environment when run")]
  public void ActivateOptionsDisablesAppenderIfSourceDoesntExist()
  {
    EventLogAppender eventAppender = new();
    eventAppender.ActivateOptions();
    Assert.Equal(Level.Off, eventAppender.Threshold);
  }

  /// <summary>
  /// ReportEventW takes a null terminated string, so a NUL in content ends the stored record
  /// there and silently drops whatever the layout rendered after it. Measured on Windows 11
  /// 26200: WriteEntry does not throw, and only the prefix is stored.
  /// </summary>
  [Fact]
  public void NulCharactersAreEscaped()
    => Assert.Equal("before\\0after", PrepareEventText("before\0after", 100));

  /// <summary>
  /// The escape doubles each NUL, so it has to happen before the limit is applied. Escaping
  /// afterwards would push a message near the limit back over it.
  /// </summary>
  [Fact]
  public void EscapingHappensBeforeTheLimitIsApplied()
  {
    const int maxSize = 4;

    string prepared = PrepareEventText("\0\0\0", maxSize);

    // Equality is ordinal, and pins the length and the absence of a NUL in one go. Escaping the
    // three NULs gives six characters, so the limit has to cut it back to four.
    Assert.Equal(@"\0\0", prepared);
  }

  /// <summary>A message within the limit and without a NUL comes through untouched.</summary>
  [Fact]
  public void MessagesWithinTheLimitAreUnchanged()
    => Assert.Equal("field=1\tfield=2", PrepareEventText("field=1\tfield=2", 100));

  private static string PrepareEventText(string rendered, int maxSize)
    => typeof(EventLogAppender).Invoke<string>(nameof(PrepareEventText), [rendered, maxSize]);

  /// <summary>
  /// The limit is a whole record budget: the source is spent from it one character for one, so a
  /// longer ApplicationName has to leave less room for the message.
  /// </summary>
  [Fact]
  public void TheSourceNameIsSpentFromTheMessageBudget()
  {
    const int difference = 44;
    int shortSource = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = "abc" });
    int longSource = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = new('a', 3 + difference) });

    Assert.Equal(difference, shortSource - longSource);
  }

  /// <summary>
  /// And so is the log name, which is the half of the budget that was not expected.
  /// </summary>
  [Fact]
  public void TheLogNameIsSpentFromTheMessageBudgetToo()
  {
    const int difference = 7;
    int shortLog = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = "abc" });
    int longLog = GetMaxMessageSize(new() { LogName = new('L', 11 + difference), ApplicationName = "abc" });

    Assert.Equal(difference, shortLog - longLog);
  }

  /// <summary>Names long enough to exhaust the budget must not produce a negative length.</summary>
  [Fact]
  public void TheLimitNeverGoesBelowZero()
    => Assert.Equal(0,
      GetMaxMessageSize(new() { LogName = new('L', 40000), ApplicationName = "abc" }));

  private static int GetMaxMessageSize(EventLogAppender appender)
    => appender.Invoke<int>(nameof(GetMaxMessageSize));
}

#endif // NET462_OR_GREATER
