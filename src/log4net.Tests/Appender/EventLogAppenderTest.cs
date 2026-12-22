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

using System;
using System.Diagnostics;
using System.Linq;
using System.Text;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// Used for internal unit testing the <see cref="EventLogAppender"/> class.
/// </summary>
/// <remarks>
/// Used for internal unit testing the <see cref="EventLogAppender"/> class.
/// </remarks>
[TestFixture]
public sealed class EventLogAppenderTest
{
  /// <summary>
  /// Verifies that for each event log level, the correct system
  /// event log enumeration is returned
  /// </summary>
  [Test]
  public void TestGetEntryTypeForExistingApplicationName()
  {
    EventLogAppender eventAppender = new() { ApplicationName = "Winlogon" };
    eventAppender.ActivateOptions();

    Assert.That(eventAppender.GetEntryType(Level.All),
      Is.EqualTo(EventLogEntryType.Information));

    Assert.That(eventAppender.GetEntryType(Level.Debug),
      Is.EqualTo(EventLogEntryType.Information));

    Assert.That(eventAppender.GetEntryType(Level.Info),
      Is.EqualTo(EventLogEntryType.Information));

    Assert.That(eventAppender.GetEntryType(Level.Warn),
      Is.EqualTo(EventLogEntryType.Warning));

    Assert.That(eventAppender.GetEntryType(Level.Error),
      Is.EqualTo(EventLogEntryType.Error));

    Assert.That(eventAppender.GetEntryType(Level.Fatal),
      Is.EqualTo(EventLogEntryType.Error));

    Assert.That(eventAppender.GetEntryType(Level.Off),
      Is.EqualTo(EventLogEntryType.Error));
  }

  /// <summary>
  /// ActivateOption tries to create an event source if it doesn't exist but this is going to fail on more modern Windows versions unless the code is run with local administrator privileges.
  /// </summary>
  [Test]
  [Ignore("seems to require administrator privileges or a specific environment when run")]
  public void ActivateOptionsDisablesAppenderIfSourceDoesntExist()
  {
    EventLogAppender eventAppender = new();
    eventAppender.ActivateOptions();
    Assert.That(eventAppender.Threshold, Is.EqualTo(Level.Off));
  }

  /// <summary>
  /// Pin, passes without the range check too: an ID from 0 to 65535 is used, whether it is a number or a text.
  /// </summary>
  [TestCase(0, 0)]
  [TestCase("0", 0)]
  [TestCase(1001L, 1001)]
  [TestCase(65535, 65535)]
  [TestCase("65535", 65535)]
  public void AnEventIdInTheRangeIsUsed(object property, int expected)
  {
    int eventId = GetEventId(property, out RecordingErrorHandler errorHandler);

    Assert.That(eventId, Is.EqualTo(expected));
    Assert.That(errorHandler.Messages, Is.Empty);
  }

  /// <summary>EventLog.WriteEntry refuses an ID outside 0 to 65535, which cost the event.</summary>
  [TestCase(-1, "-1")]
  [TestCase("-1", "-1")]
  [TestCase(65536, "65536")]
  [TestCase(70000, "70000")]
  [TestCase("65536", "65536")]
  [TestCase("70000", "70000")]
  public void AnEventIdOutsideTheRangeIsReportedAndReplaced(object property, string reported)
  {
    int eventId = GetEventId(property, out RecordingErrorHandler errorHandler);

    Assert.That(eventId, Is.EqualTo(ConfiguredEventId));
    string[] expected = [$"Event ID property [{reported}] is outside the range 0 to 65535."];
    Assert.That(errorHandler.Messages, Is.EqualTo(expected));
  }

  /// <summary>Pin, passes without the range check too: a text that is no number is reported.</summary>
  [Test]
  public void AnEventIdThatIsNoNumberIsReportedAndReplaced()
  {
    int eventId = GetEventId("abc", out RecordingErrorHandler errorHandler);

    Assert.That(eventId, Is.EqualTo(ConfiguredEventId));
    string[] expected = ["Unable to parse event ID property [abc]."];
    Assert.That(errorHandler.Messages, Is.EqualTo(expected));
  }

  /// <summary>Pin, passes without the range check too: without a value there is nothing to report.</summary>
  [TestCase("")]
  [TestCase(null)]
  public void AMissingEventIdGivesTheConfiguredOne(string? property)
  {
    int eventId = GetEventId(property, out RecordingErrorHandler errorHandler);

    Assert.That(eventId, Is.EqualTo(ConfiguredEventId));
    Assert.That(errorHandler.Messages, Is.Empty);
  }

  /// <summary>
  /// The write has no source here, so it fails before it stores anything. The ID is reported first.
  /// </summary>
  [Test]
  public void AppendReadsTheEventId()
  {
    RecordingErrorHandler errorHandler = new();
    LoggingEvent loggingEvent = new(new() { Level = Level.Warn, Message = "message" });
    loggingEvent.Properties["EventID"] = 70000;

    CreateAppenderWithoutSource(errorHandler).DoAppend(loggingEvent);

    string[] expected =
    [
      "Event ID property [70000] is outside the range 0 to 65535.",
      "Unable to write to event log [Application] using source []"
    ];
    Assert.That(errorHandler.Messages, Is.EqualTo(expected));
  }

  /// <summary>The event is written with the ID of the property, or with the configured one.</summary>
  [TestCase(1001, 1001)]
  [TestCase(70000, ConfiguredEventId)]
  public void AppendWritesWithTheEventId(int property, int expected)
  {
    int written = -1;
    Action<string, string, EventLogEntryType, int, short> writeEntry = (_, _, _, eventId, _) => written = eventId;
    EventLogAppender appender = new()
    {
      EventId = ConfiguredEventId, ErrorHandler = new RecordingErrorHandler(), Layout = new PatternLayout("%message")
    };
    appender.SetFieldValue("_writeEntry", writeEntry);
    LoggingEvent loggingEvent = new(new() { Level = Level.Warn, Message = "message" });
    loggingEvent.Properties["EventID"] = property;

    appender.DoAppend(loggingEvent);

    Assert.That(written, Is.EqualTo(expected));
  }

  private static EventLogAppender CreateAppenderWithoutSource(RecordingErrorHandler errorHandler)
    => new() { ApplicationName = string.Empty, ErrorHandler = errorHandler, Layout = new PatternLayout("%message") };

  private const int ConfiguredEventId = 42;

  /// <summary>Asks the appender for the ID of an event with the given property, null for none.</summary>
  private static int GetEventId(object? property, out RecordingErrorHandler errorHandler)
  {
    errorHandler = new();
    EventLogAppender appender = new() { EventId = ConfiguredEventId, ErrorHandler = errorHandler };
    LoggingEvent loggingEvent = new(new() { Level = Level.Warn, Message = "message" });
    if (property is not null)
    {
      loggingEvent.Properties["EventID"] = property;
    }
    return appender.Invoke<int>(nameof(GetEventId), [loggingEvent]);
  }

  /// <summary>
  /// ReportEventW takes a null terminated string, so a NUL in content ends the stored record
  /// there and silently drops whatever the layout rendered after it. Measured on Windows 11
  /// 26200: WriteEntry does not throw, and only the prefix is stored.
  /// </summary>
  [Test]
  public void NulCharactersAreEscaped()
    => Assert.That(PrepareEventText("before\0after", 100), Is.EqualTo("before\\0after"));

  /// <summary>
  /// The escape doubles each NUL, so it has to happen before the limit is applied. Escaping
  /// afterwards would push a message near the limit back over it.
  /// </summary>
  [Test]
  public void EscapingHappensBeforeTheLimitIsApplied()
  {
    const int maxSize = 18;

    string prepared = PrepareEventText(new('\0', 10), maxSize);

    // Equality is ordinal, and pins the length and the absence of a NUL in one go. Escaping the
    // ten NULs gives twenty characters, and the mark takes fourteen of the eighteen allowed.
    Assert.That(prepared, Is.EqualTo(@"\0\0...[truncated]"));
  }

  /// <summary>A record that was cut shows it, and the mark counts towards the limit.</summary>
  [Test]
  public void ATextOverTheLimitEndsWithTheMark()
    => Assert.That(PrepareEventText("0123456789012345678901", 21), Is.EqualTo("0123456...[truncated]"));

  /// <summary>Pin, passes without the fix too: the last text that fits is not cut.</summary>
  [Test]
  public void ATextOfExactlyTheLimitIsUnchanged()
    => Assert.That(PrepareEventText("012345678901234567890", 21), Is.EqualTo("012345678901234567890"));

  /// <summary>A pair of surrogates stays whole, so an odd rest of the limit is one character shorter.</summary>
  [TestCase(18)]
  [TestCase(19)]
  public void ACutKeepsAnEmojiWhole(int maxSize)
  {
    string prepared = PrepareEventText(string.Concat(Enumerable.Repeat("\U0001F600", 10)), maxSize);

    // Compared as bytes: a lone surrogate in a failure message aborts the whole test run.
    Assert.That(Encoding.UTF8.GetBytes(prepared),
      Is.EqualTo(Encoding.UTF8.GetBytes("\U0001F600\U0001F600...[truncated]")));
  }

  /// <summary>
  /// The reported length is the one of the written text. With the odd limit the cut would split a pair,
  /// so the text is one shorter. The write has no source here, so it fails before it stores anything.
  /// </summary>
  [TestCase(30612, 30612)]
  [TestCase(30611, 30610)]
  public void TheReportedLengthIsTheOneOfTheWrittenText(int limit, int written)
  {
    string text = string.Concat(Enumerable.Repeat("\U0001F600", 20000));
    RecordingErrorHandler errorHandler = new();
    EventLogAppender appender = CreateAppenderWithoutSource(errorHandler);
    // A longer log name takes the limit down to the wanted one, whatever the name of the computer is.
    appender.LogName = new('L', appender.LogName.Length + GetMaxMessageSize(appender) - limit);

    LoggingEvent loggingEvent = new(new() { Level = Level.Warn, Message = text });
    appender.DoAppend(loggingEvent);

    Assert.That(errorHandler.Messages, Has.Count.EqualTo(2));
    Assert.That(errorHandler.Messages[0],
      Does.StartWith($"Truncated a logging event from 40000 to {written} characters for log [{appender.LogName}]"));
    Assert.That(errorHandler.Messages[0],
      Does.EndWith("using source []. The end of what the layout rendered is not in the record."));
  }

  /// <summary>A message within the limit and without a NUL comes through untouched.</summary>
  [Test]
  public void MessagesWithinTheLimitAreUnchanged()
    => Assert.That(PrepareEventText("field=1\tfield=2", 100), Is.EqualTo("field=1\tfield=2"));

  private static string PrepareEventText(string rendered, int maxSize)
    => typeof(EventLogAppender).Invoke<string>(nameof(PrepareEventText), [rendered, maxSize]);

  /// <summary>
  /// The limit is a whole record budget: the source is spent from it one character for one, so a
  /// longer ApplicationName has to leave less room for the message.
  /// </summary>
  [Test]
  public void TheSourceNameIsSpentFromTheMessageBudget()
  {
    const int difference = 44;
    int shortSource = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = "abc" });
    int longSource = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = new('a', 3 + difference) });

    Assert.That(shortSource - longSource, Is.EqualTo(difference));
  }

  /// <summary>
  /// And so is the log name, which is the half of the budget that was not expected.
  /// </summary>
  [Test]
  public void TheLogNameIsSpentFromTheMessageBudgetToo()
  {
    const int difference = 7;
    int shortLog = GetMaxMessageSize(new() { LogName = "Application", ApplicationName = "abc" });
    int longLog = GetMaxMessageSize(new() { LogName = new('L', 11 + difference), ApplicationName = "abc" });

    Assert.That(shortLog - longLog, Is.EqualTo(difference));
  }

  /// <summary>Names long enough to exhaust the budget must not produce a negative length.</summary>
  [Test]
  public void TheLimitNeverGoesBelowZero()
    => Assert.That(GetMaxMessageSize(new() { LogName = new('L', 40000), ApplicationName = "abc" }),
      Is.EqualTo(0));

  private static int GetMaxMessageSize(EventLogAppender appender)
    => appender.Invoke<int>(nameof(GetMaxMessageSize));
}

#endif // NET462_OR_GREATER
