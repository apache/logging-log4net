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
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
#if NET8_0_OR_GREATER
using System.Linq;
#endif
using System.Runtime.CompilerServices;
using System.Threading;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Layout.Pattern;
using log4net.Repository;
using log4net.Tests.Appender;
using log4net.Util;
using NUnit.Framework;

namespace log4net.Tests.Layout;

/// <summary>
/// Used for internal unit testing the <see cref="PatternLayout"/> class.
/// </summary>
[TestFixture]
public class PatternLayoutTest
{
  private CultureInfo? _currentCulture;
  private CultureInfo? _currentUiCulture;

  /// <summary>
  /// Renders in the invariant culture, so that the dates and numbers the tests assert on do not
  /// depend on the machine's locale.
  /// </summary>
  [SetUp]
  public void SetUp()
  {
    // set correct thread culture
    _currentCulture = Thread.CurrentThread.CurrentCulture;
    _currentUiCulture = Thread.CurrentThread.CurrentUICulture;
    Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
  }

  /// <summary>
  /// Removes the context property the tests set and restores the culture <see cref="SetUp"/> replaced.
  /// </summary>
  [TearDown]
  public void TearDown()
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
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread properties value set");
    stringAppender.Reset();

    ThreadContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test thread properties value set");
    stringAppender.Reset();

    ThreadContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread properties value removed");
    stringAppender.Reset();
  }

  /// <summary>
  /// Pin, passes without the fix too: %property without a key writes the event properties as <c>{key=value}</c>.
  /// </summary>
  [Test]
  public void PropertyPatternWithoutAKeyWritesAllProperties()
  {
    LoggingEventData data = new()
    {
      LoggerName = nameof(PropertyPatternWithoutAKeyWritesAllProperties),
      Level = Level.Info,
      Properties = new() { ["payee"] = new[] { "carol", "dave" } },
    };
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    PatternLayout layout = NewPatternLayout("%property");
    using StringWriter writer = new();

    layout.Format(writer, new LoggingEvent(null, rep, data));

    Assert.That(writer.ToString(), Is.EqualTo("{payee=String[] {carol, dave}}"));
  }

  /// <summary>
  /// %stacktrace{2} names the method that logged the event.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Does.EndWith("PatternLayoutTest.TestStackTracePattern"), "stack trace value set");
    stringAppender.Reset();
  }

  /// <summary>
  /// %stacktracedetail names every parameter of each method, whether it has none, one or more.
  /// </summary>
  [Test]
  public void StackTraceDetailShowsEveryParameter()
  {
    StringAppender stringAppender = new() { Layout = NewPatternLayout("%stacktracedetail") };
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log = LogManager.GetLogger(rep.Name, nameof(StackTraceDetailShowsEveryParameter));

    log.Info("no parameter");
    Assert.That(TakeOutput(), Does.EndWith("PatternLayoutTest.StackTraceDetailShowsEveryParameter()"));

    LogWithOneParameter(log);
    Assert.That(TakeOutput(), Does.EndWith("PatternLayoutTest.LogWithOneParameter(log4net.ILog log)"));

    LogWithTwoParameters(log, 1);
    Assert.That(TakeOutput(), Does.EndWith("PatternLayoutTest.LogWithTwoParameters(log4net.ILog log, System.Int32 number)"));

    LogWithListParameter([log]);
    Assert.That(TakeOutput(),
      Does.EndWith("PatternLayoutTest.LogWithListParameter(System.Collections.Generic.List`1[log4net.ILog] logs)"));

    LogWithTypeParameter(log);
    Assert.That(TakeOutput(), Does.EndWith("PatternLayoutTest.LogWithTypeParameter(T log)"));

    LogWithRefParameter(ref log);
    Assert.That(TakeOutput(), Does.EndWith("PatternLayoutTest.LogWithRefParameter(log4net.ILog& log)"));

    string TakeOutput()
    {
      string output = stringAppender.GetString();
      stringAppender.Reset();
      return output;
    }
  }

  /// <summary>
  /// %stacktracedetail{2} names the parameters of both frames.
  /// </summary>
  [Test]
  public void StackTraceDetailShowsTheParametersOfEachFrame()
  {
    StringAppender stringAppender = new() { Layout = NewPatternLayout("%stacktracedetail{2}") };
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    LogWithTwoParameters(LogManager.GetLogger(rep.Name, nameof(StackTraceDetailShowsTheParametersOfEachFrame)), 2);

    string[] frames = stringAppender.GetString().Split([" > "], StringSplitOptions.None);
    Assert.That(frames, Has.Length.EqualTo(2));
    Assert.That(frames[0], Does.EndWith("PatternLayoutTest.LogWithTwoParameters(log4net.ILog log, System.Int32 number)"));
    Assert.That(frames[1], Does.EndWith("PatternLayoutTest.LogWithOneParameter(log4net.ILog log)"));
  }

  // .NET Framework inlines a method that has only NoOptimization
  private const MethodImplOptions KeepFrame = MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization;

  [MethodImpl(KeepFrame)]
  private static void LogWithOneParameter(ILog log) => log.Info("one parameter");

  [MethodImpl(KeepFrame)]
  private static void LogWithTwoParameters(ILog log, int number)
  {
    if (number == 2)
    {
      LogWithOneParameter(log);
    }
    else
    {
      log.Info("two parameters");
    }
  }

  [MethodImpl(KeepFrame)]
  private static void LogWithListParameter(List<ILog> logs) => logs[0].Info("list parameter");

  [MethodImpl(KeepFrame)]
  private static void LogWithTypeParameter<T>(T log) where T : ILog => log.Info("type parameter");

  [MethodImpl(KeepFrame)]
  private static void LogWithRefParameter(ref ILog log) => log.Info("ref parameter");

  /// <summary>
  /// %property{key} renders a value taken from <see cref="GlobalContext"/>, and the null text while
  /// the property is unset or has been removed again.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no global properties value set");
    stringAppender.Reset();

    GlobalContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test global properties value set");
    stringAppender.Reset();

    GlobalContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test global properties value removed");
    stringAppender.Reset();
  }

  /// <summary>
  /// A converter registered with <c>AddConverter</c> is picked up by its name in the conversion
  /// pattern.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("TestMessage"), "%TestAddingCustomPattern not registered");
    stringAppender.Reset();
  }

  /// <summary>
  /// A <see cref="NamedPatternConverter"/> without a precision renders the whole name, dots and all.
  /// The empty string, a bare dot and a leading or trailing dot are covered, because those are where
  /// an off by one in the index arithmetic would show.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("NoDots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("One.Dot");
    Assert.That(stringAppender.GetString(), Is.EqualTo("One.Dot"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    Assert.That(stringAppender.GetString(), Is.EqualTo("Tw.o.Dots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    Assert.That(stringAppender.GetString(), Is.EqualTo("TrailingDot."), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    Assert.That(stringAppender.GetString(), Is.EqualTo(".LeadingDot"), "%message-as-name not registered");
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    Assert.That(stringAppender.GetString(), Is.EqualTo(string.Empty), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".");
    Assert.That(stringAppender.GetString(), Is.EqualTo("."), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("x");
    Assert.That(stringAppender.GetString(), Is.EqualTo("x"), "%message-as-name not registered");
    stringAppender.Reset();
  }

  /// <summary>
  /// A precision of 1 keeps the last dot separated component, and leaves a name that ends in a dot,
  /// or has no dot at all, as it is.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("NoDots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("One.Dot");
    Assert.That(stringAppender.GetString(), Is.EqualTo("Dot"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    Assert.That(stringAppender.GetString(), Is.EqualTo("Dots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    Assert.That(stringAppender.GetString(), Is.EqualTo("TrailingDot."), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    Assert.That(stringAppender.GetString(), Is.EqualTo("LeadingDot"), "%message-as-name not registered");
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    Assert.That(stringAppender.GetString(), Is.EqualTo(string.Empty), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("x");
    Assert.That(stringAppender.GetString(), Is.EqualTo("x"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".");
    Assert.That(stringAppender.GetString(), Is.EqualTo("."), "%message-as-name not registered");
    stringAppender.Reset();
  }

  /// <summary>
  /// A precision of 2 keeps the last two dot separated components.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("NoDots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("One.Dot");
    Assert.That(stringAppender.GetString(), Is.EqualTo("One.Dot"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("Tw.o.Dots");
    Assert.That(stringAppender.GetString(), Is.EqualTo("o.Dots"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("TrailingDot.");
    Assert.That(stringAppender.GetString(), Is.EqualTo("TrailingDot."), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".LeadingDot");
    Assert.That(stringAppender.GetString(), Is.EqualTo("LeadingDot"), "%message-as-name not registered");
    stringAppender.Reset();

    // empty string and other evil combinations as tests for of-by-one mistakes in index calculations
    log1.Info(string.Empty);
    Assert.That(stringAppender.GetString(), Is.EqualTo(string.Empty), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info("x");
    Assert.That(stringAppender.GetString(), Is.EqualTo("x"), "%message-as-name not registered");
    stringAppender.Reset();

    log1.Info(".");
    Assert.That(stringAppender.GetString(), Is.EqualTo("."), "%message-as-name not registered");
    stringAppender.Reset();
  }

  /// <summary>
  /// The dots are found under every culture; Thai collation ignores them.
  /// </summary>
  [TestCase("")]
  [TestCase("th-TH")]
  [TestCase("tr-TR")]
  public void NamedPatternConverterPrecisionDoesNotFollowTheCulture(string culture)
  {
    PatternLayout layout = NewPatternLayout();
    layout.AddConverter("message-as-name", typeof(MessageAsNamePatternConverter));
    layout.ConversionPattern = "%message-as-name{1}|%message-as-name{2}|%message-as-name{9}";
    layout.ActivateOptions();
    StringAppender stringAppender = new() { Layout = layout };
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log = LogManager.GetLogger(rep.Name, nameof(NamedPatternConverterPrecisionDoesNotFollowTheCulture));
    Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);

    Assert.That(Render("a.b.c"), Is.EqualTo("c|b.c|a.b.c"));
    Assert.That(Render("a.b.c."), Is.EqualTo("c.|b.c.|a.b.c."), "trailing dot");
    Assert.That(Render("a..c"), Is.EqualTo("c|.c|a..c"), "empty part");
    Assert.That(Render("abc"), Is.EqualTo("abc|abc|abc"), "no dot");
    Assert.That(Render("a.b\u200B"), Is.EqualTo("b\u200B|a.b\u200B|a.b\u200B"), "ignorable character at the end");
    Assert.That(Render("a.b.\u200B"), Is.EqualTo("\u200B|b.\u200B|a.b.\u200B"), "ignorable character after the last dot");

    string Render(string name)
    {
      log.Info(name);
      string output = stringAppender.GetString();
      stringAppender.Reset();
      return output;
    }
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
  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText));

    stringAppender.Reset();
  }

  /// <summary>
  /// Two %utcdate converters in one pattern each render in their own format, and both follow the
  /// timestamp of the event rather than reusing what they rendered for the previous one.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("13:01:02,123 - 2025-02-10 13:01:02,123"));
    stringAppender.Reset();
    logger.Logger.Log(new(new() { TimeStampUtc = new(2025, 02, 10, 13, 01, 03, 123, DateTimeKind.Utc), Message = "test", Level = Level.Info }));
    Assert.That(stringAppender.GetString(), Is.EqualTo("13:01:03,123 - 2025-02-10 13:01:03,123"));
  }

#if NET8_0_OR_GREATER
  /// <summary>
  /// A date format with microsecond precision renders all six fractional digits.
  /// </summary>
  [Test]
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
    Assert.That(stringAppender.GetString(), Is.EqualTo("20250210 13:01:02.123456"));
  }

  /// <summary>
  /// Microsecond timestamps stay distinct across events logged in a tight loop, so no part of the
  /// rendered date is cached between events.
  /// </summary>
  [Test]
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
    Assert.That(lines, Has.Length.EqualTo(lines.Distinct().Count()), "no duplicate timestamps allowed");
  }
#endif

  /// <summary>
  /// An exception member that throws is written as an error text, and the rest of the record follows.
  /// </summary>
  [TestCase("source")]
  [TestCase("message")]
  [TestCase("helplink")]
  [TestCase("stacktrace")]
  public void ExceptionMemberThatThrowsIsWrittenAsAnErrorText(string option)
  {
    PatternLayout layout = NewPatternLayout("%exception{" + option + "}|end");
    LoggingEvent loggingEvent = new(GetType(), null, "test", Level.Error, "m", new MembersThrowException());
    using StringWriter writer = new();

    // The failure is reported through the internal log.
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Assert.That(() => layout.Format(writer, loggingEvent), Throws.Nothing));

    Assert.That(writer.ToString(), Is.EqualTo($"<log4net.Error>Exception reading {option}</log4net.Error>|end"));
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
