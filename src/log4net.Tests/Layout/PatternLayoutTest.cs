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
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
#if NET8_0_OR_GREATER
using System.Linq;
#endif
using System.Threading;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Layout.Pattern;
using log4net.Repository;
using log4net.Tests.Appender;
using log4net.Util;
using Xunit;

namespace log4net.Tests.Layout;

/// <summary>
/// Used for internal unit testing the <see cref="PatternLayout"/> class.
/// </summary>
public class PatternLayoutTest : IDisposable
{
  private CultureInfo? _currentCulture;
  private CultureInfo? _currentUiCulture;

  /// <summary>
  /// Renders in the invariant culture, so that the dates and numbers the tests assert on do not
  /// depend on the machine's locale.
  /// </summary>
  public PatternLayoutTest()
  {
    // set correct thread culture
    _currentCulture = Thread.CurrentThread.CurrentCulture;
    _currentUiCulture = Thread.CurrentThread.CurrentUICulture;
    Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
  }

  /// <summary>
  /// Removes the context property the tests set and restores the culture <see cref="PatternLayoutTest()"/> replaced.
  /// </summary>
  public void Dispose()
  {
    Dispose(true);
    GC.SuppressFinalize(this);
  }

  /// <inheritdoc cref="Dispose()"/>
  protected virtual void Dispose(bool disposing)
  {
    TestUtils.RemovePropertyFromAllContexts();
    // restore previous culture
    Thread.CurrentThread.CurrentCulture = _currentCulture!;
    Thread.CurrentThread.CurrentUICulture = _currentUiCulture!;
  }

  /// <summary>
  /// Creates the layout every test in this fixture renders with.
  /// </summary>
  /// <returns>the layout under test</returns>
  protected virtual PatternLayout NewPatternLayout() => new();

  /// <summary>
  /// Creates the layout every test in this fixture renders with, from a conversion pattern.
  /// </summary>
  /// <param name="pattern">the conversion pattern</param>
  /// <returns>the layout under test</returns>
  protected virtual PatternLayout NewPatternLayout(string pattern) => new(pattern);

  /// <summary>
  /// %property{key} renders a value taken from <see cref="ThreadContext"/>, and the null text while
  /// the property is unset or has been removed again.
  /// </summary>
  [Fact]
  public void TestThreadPropertiesPattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, nameof(TestThreadPropertiesPattern));

    log1.Info("TestMessage");
    // Test no thread properties value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    ThreadContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    // Test thread properties value set
    Assert.Equal("val1", stringAppender.GetString());
    stringAppender.Reset();

    ThreadContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    // Test thread properties value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// %stacktrace{2} names the method that logged the event.
  /// </summary>
  [Fact]
  public void TestStackTracePattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("%stacktrace{2}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestStackTracePattern");

    log1.Info("TestMessage");
    // stack trace value set
    Assert.EndsWith("PatternLayoutTest.TestStackTracePattern", stringAppender.GetString(), StringComparison.Ordinal);
    stringAppender.Reset();
  }

  /// <summary>
  /// %property{key} renders a value taken from <see cref="GlobalContext"/>, and the null text while
  /// the property is unset or has been removed again.
  /// </summary>
  [Fact]
  public void TestGlobalPropertiesPattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, nameof(TestGlobalPropertiesPattern));

    log1.Info("TestMessage");
    // Test no global properties value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    GlobalContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    // Test global properties value set
    Assert.Equal("val1", stringAppender.GetString());
    stringAppender.Reset();

    GlobalContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    // Test global properties value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// A converter registered with <c>AddConverter</c> is picked up by its name in the conversion
  /// pattern.
  /// </summary>
  [Fact]
  public void TestAddingCustomPattern()
  {
    StringAppender stringAppender = new();
    PatternLayout layout = NewPatternLayout();

    layout.AddConverter(nameof(TestAddingCustomPattern), typeof(TestMessagePatternConverter));
    layout.ConversionPattern = "%" + nameof(TestAddingCustomPattern);
    layout.ActivateOptions();

    stringAppender.Layout = layout;

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, nameof(TestAddingCustomPattern));

    log1.Info("TestMessage");
    // %TestAddingCustomPattern not registered
    Assert.Equal("TestMessage", stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// A <see cref="NamedPatternConverter"/> without a precision renders the whole name, dots and all.
  /// The empty string, a bare dot and a leading or trailing dot are covered, because those are where
  /// an off by one in the index arithmetic would show.
  /// </summary>
  [Fact]
  public void NamedPatternConverterWithoutPrecisionShouldReturnFullName()
  {
    StringAppender stringAppender = new();
    PatternLayout layout = NewPatternLayout();
    layout.AddConverter("message-as-name", typeof(MessageAsNamePatternConverter));
    layout.ConversionPattern = "%message-as-name";
    layout.ActivateOptions();
    stringAppender.Layout = layout;
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, nameof(NamedPatternConverterWithoutPrecisionShouldReturnFullName));

    log1.Info("NoDots");
    // %message-as-name not registered
    Assert.Equal("NoDots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("One.Dot");
    // %message-as-name not registered
    Assert.Equal("One.Dot", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    // %message-as-name not registered
    Assert.Equal("Tw.o.Dots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    // %message-as-name not registered
    Assert.Equal("TrailingDot.", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    // %message-as-name not registered
    Assert.Equal(".LeadingDot", stringAppender.GetString());
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    // %message-as-name not registered
    Assert.Equal(string.Empty, stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".");
    // %message-as-name not registered
    Assert.Equal(".", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("x");
    // %message-as-name not registered
    Assert.Equal("x", stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// A precision of 1 keeps the last dot separated component, and leaves a name that ends in a dot,
  /// or has no dot at all, as it is.
  /// </summary>
  [Fact]
  public void NamedPatternConverterWithPrecision1ShouldStripLeadingStuffIfPresent()
  {
    StringAppender stringAppender = new();
    PatternLayout layout = NewPatternLayout();
    layout.AddConverter("message-as-name", typeof(MessageAsNamePatternConverter));
    layout.ConversionPattern = "%message-as-name{1}";
    layout.ActivateOptions();
    stringAppender.Layout = layout;
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, nameof(NamedPatternConverterWithPrecision1ShouldStripLeadingStuffIfPresent));

    log1.Info("NoDots");
    // %message-as-name not registered
    Assert.Equal("NoDots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("One.Dot");
    // %message-as-name not registered
    Assert.Equal("Dot", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    // %message-as-name not registered
    Assert.Equal("Dots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    // %message-as-name not registered
    Assert.Equal("TrailingDot.", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    // %message-as-name not registered
    Assert.Equal("LeadingDot", stringAppender.GetString());
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    // %message-as-name not registered
    Assert.Equal(string.Empty, stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("x");
    // %message-as-name not registered
    Assert.Equal("x", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".");
    // %message-as-name not registered
    Assert.Equal(".", stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// A precision of 2 keeps the last two dot separated components.
  /// </summary>
  [Fact]
  public void NamedPatternConverterWithPrecision2ShouldStripLessLeadingStuffIfPresent()
  {
    StringAppender stringAppender = new();
    PatternLayout layout = NewPatternLayout();
    layout.AddConverter("message-as-name", typeof(MessageAsNamePatternConverter));
    layout.ConversionPattern = "%message-as-name{2}";
    layout.ActivateOptions();
    stringAppender.Layout = layout;
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, nameof(NamedPatternConverterWithPrecision2ShouldStripLessLeadingStuffIfPresent));

    log1.Info("NoDots");
    // %message-as-name not registered
    Assert.Equal("NoDots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("One.Dot");
    // %message-as-name not registered
    Assert.Equal("One.Dot", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    // %message-as-name not registered
    Assert.Equal("o.Dots", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    // %message-as-name not registered
    Assert.Equal("TrailingDot.", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    // %message-as-name not registered
    Assert.Equal("LeadingDot", stringAppender.GetString());
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    // %message-as-name not registered
    Assert.Equal(string.Empty, stringAppender.GetString());
    stringAppender.Reset();

    log1.Info("x");
    // %message-as-name not registered
    Assert.Equal("x", stringAppender.GetString());
    stringAppender.Reset();

    log1.Info(".");
    // %message-as-name not registered
    Assert.Equal(".", stringAppender.GetString());
    stringAppender.Reset();
  }

  /// <summary>
  /// Converter to include event message
  /// </summary>
  [SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Reflection")]
  private sealed class TestMessagePatternConverter : PatternLayoutConverter
  {
    /// <summary>
    /// Convert the pattern to the rendered message
    /// </summary>
    /// <param name="writer"><see cref="TextWriter" /> that will receive the formatted result.</param>
    /// <param name="loggingEvent">the event being logged</param>
    /// <returns>the relevant location information</returns>
    protected override void Convert(TextWriter writer, LoggingEvent loggingEvent) => loggingEvent.WriteRenderedMessage(writer);
  }

  /// <summary>
  /// %exception{stacktrace} renders the null text rather than the stack trace of the logged exception.
  /// </summary>
  [Fact]
  public void TestExceptionPattern()
  {
    StringAppender stringAppender = new();
    PatternLayout layout = NewPatternLayout("%exception{stacktrace}");
    stringAppender.Layout = layout;

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, nameof(TestExceptionPattern));

    InvalidOperationException exception = new("Oh no!");
    log1.Info("TestMessage", exception);

    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());

    stringAppender.Reset();
  }

  /// <summary>
  /// Two %utcdate converters in one pattern each render in their own format, and both follow the
  /// timestamp of the event rather than reusing what they rendered for the previous one.
  /// </summary>
  [Fact]
  public void ConvertMultipleDatePatternsTest()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("%utcdate{ABSOLUTE} - %utcdate{ISO8601}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog logger = LogManager.GetLogger(rep.Name, nameof(ConvertMultipleDatePatternsTest));

    logger.Logger.Log(new(new() { TimeStampUtc = new(2025, 02, 10, 13, 01, 02, 123, DateTimeKind.Utc), Message = "test", Level = Level.Info }));
    Assert.Equal("13:01:02,123 - 2025-02-10 13:01:02,123", stringAppender.GetString());
    stringAppender.Reset();
    logger.Logger.Log(new(new() { TimeStampUtc = new(2025, 02, 10, 13, 01, 03, 123, DateTimeKind.Utc), Message = "test", Level = Level.Info }));
    Assert.Equal("13:01:03,123 - 2025-02-10 13:01:03,123", stringAppender.GetString());
  }

#if NET8_0_OR_GREATER
  /// <summary>
  /// A date format with microsecond precision renders all six fractional digits.
  /// </summary>
  [Fact]
  public void ConvertMicrosecondsPatternTest()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("%utcdate{yyyyMMdd HH:mm:ss.ffffff}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog logger = LogManager.GetLogger(rep.Name, nameof(ConvertMicrosecondsPatternTest));

    logger.Logger.Log(new(new() { TimeStampUtc = new(2025, 02, 10, 13, 01, 02, 123, 456, DateTimeKind.Utc), Message = "test", Level = Level.Info }));
    Assert.Equal("20250210 13:01:02.123456", stringAppender.GetString());
  }

  /// <summary>
  /// Microsecond timestamps stay distinct across events logged in a tight loop, so no part of the
  /// rendered date is cached between events.
  /// </summary>
  [Fact]
  public void ConvertMultipleMicrosecondsPatternTest()
  {
    StringAppender stringAppender = new()
    {
      Layout = NewPatternLayout("[%date{yyyyMMdd HH:mm:ss.ffffff}] [%-5level] [%thread] - %message%newline")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog logger = LogManager.GetLogger(rep.Name, nameof(ConvertMultipleMicrosecondsPatternTest));

    for (int i = 0; i < 100; i++)
    {
      logger.Info(null);
      Thread.Sleep(1);
    }
    string[] lines = stringAppender.GetString().Split('\n');
    // no duplicate timestamps allowed
    Assert.Equal(lines.Distinct().Count(), lines.Length);
  }
#endif

  /// <summary>
  /// An exception member that throws is written as an error text, and the rest of the record follows.
  /// </summary>
  [Theory]
  [InlineData("source")]
  [InlineData("message")]
  [InlineData("helplink")]
  [InlineData("stacktrace")]
  public void ExceptionMemberThatThrowsIsWrittenAsAnErrorText(string option)
  {
    PatternLayout layout = NewPatternLayout("%exception{" + option + "}|end");
    LoggingEvent loggingEvent = new(GetType(), null, "test", Level.Error, "m", new MembersThrowException());
    using StringWriter writer = new();

    // The failure is reported through the internal log.
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Assert.Null(Record.Exception(() => layout.Format(writer, loggingEvent))));

    Assert.Equal($"<log4net.Error>Exception reading {option}</log4net.Error>|end", writer.ToString());
  }

  /// <summary>
  /// Converter that treats the message of an event as the name a <see cref="NamedPatternConverter"/>
  /// works on, so that the precision handling can be exercised with arbitrary input.
  /// </summary>
  [SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Reflection")]
  private sealed class MessageAsNamePatternConverter : NamedPatternConverter
  {
    /// <inheritdoc/>
    protected override string GetFullyQualifiedName(LoggingEvent loggingEvent) => loggingEvent.MessageObject?.ToString() ?? string.Empty;
  }
}

/// <summary>
/// An exception whose overridable members throw.
/// </summary>
public sealed class MembersThrowException : Exception
{
  /// <inheritdoc/>
  public override string Message => throw new InvalidOperationException("Message failed");

  /// <inheritdoc/>
  public override string? Source
  {
    get => throw new InvalidOperationException("Source failed");
    set { }
  }

  /// <inheritdoc/>
  public override string? StackTrace => throw new InvalidOperationException("StackTrace failed");

  /// <inheritdoc/>
  public override string? HelpLink
  {
    get => throw new InvalidOperationException("HelpLink failed");
    set { }
  }
}
