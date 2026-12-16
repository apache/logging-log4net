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
using System.Xml;

using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender;
using log4net.Util;

using Xunit;
using System.Globalization;

namespace log4net.Tests.Layout;

public sealed class XmlLayoutTest : IDisposable
{
  private CultureInfo? _currentCulture;
  private CultureInfo? _currentUiCulture;

  /// <summary>Prepares each test.</summary>
  public XmlLayoutTest()
  {
    // set correct thread culture
    _currentCulture = System.Threading.Thread.CurrentThread.CurrentCulture;
    _currentUiCulture = System.Threading.Thread.CurrentThread.CurrentUICulture;
    System.Threading.Thread.CurrentThread.CurrentCulture = System.Threading.Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;
  }

  /// <summary>Cleans up after each test.</summary>
  public void Dispose()
  {
    // restore previous culture
    System.Threading.Thread.CurrentThread.CurrentCulture = _currentCulture!;
    System.Threading.Thread.CurrentThread.CurrentUICulture = _currentUiCulture!;
  }

  /// <summary>
  /// Build a basic <see cref="LoggingEventData"/> object with some default values.
  /// </summary>
  /// <returns>A useful LoggingEventData object</returns>
  private LoggingEventData CreateBaseEvent()
  {
    return new LoggingEventData
    {
      Domain = "Tests",
      ExceptionString = "",
      Identity = "TestRunner",
      Level = Level.Info,
      LocationInfo = new LocationInfo(GetType()),
      LoggerName = "TestLogger",
      Message = "Test message",
      ThreadName = "TestThread",
      TimeStampUtc = DateTime.Today.ToUniversalTime(),
      UserName = "TestRunner",
      Properties = new PropertiesDictionary()
    };
  }

  private static string CreateEventNode(string message)
  {
    return string.Format("<{0}event logger=\"TestLogger\" timestamp=\"{2}\" level=\"INFO\" thread=\"TestThread\" domain=\"Tests\" identity=\"TestRunner\" username=\"TestRunner\"{1}><{0}message>{3}</{0}message></{0}event>" +
      Environment.NewLine,
#if NETCOREAPP
      "log4net:", @" xmlns:log4net=""log4net""",
#else
      string.Empty, string.Empty,
#endif
      XmlConvert.ToString(DateTime.Today, XmlDateTimeSerializationMode.Local),
      message);
  }

  private static string CreateEventNode(string key, string value)
  {
    return string.Format("<{0}event logger=\"TestLogger\" timestamp=\"{2}\" level=\"INFO\" thread=\"TestThread\" domain=\"Tests\" identity=\"TestRunner\" username=\"TestRunner\"{1}><{0}message>Test message</{0}message><{0}properties><{0}data name=\"{3}\" value=\"{4}\" /></{0}properties></{0}event>" + Environment.NewLine,
#if NETCOREAPP
      "log4net:", @" xmlns:log4net=""log4net""",
#else
      string.Empty, string.Empty,
#endif
     XmlConvert.ToString(DateTime.Today, XmlDateTimeSerializationMode.Local), key, value);
  }

  [Fact]
  public void TestBasicEventLogging()
  {
    using TextWriter writer = new StringWriter();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("Test message");

    Assert.Equal(expected, writer.ToString());
  }

  /// <summary>
  /// Verifies that the message stays in its event through the writer of the current target.
  /// A real marker followed by a combining mark is missed by a linguistic search, and then
  /// throws only on net462: XmlWriter.Create splits the section itself on the other targets.
  /// </summary>
  [Theory]
  [InlineData("<a><b><c>]\u00AD]>")]
  [InlineData("]]>\u0301<<<<<<<<<<")]
  [InlineData("<a><b><c>]\U000E0020]>")]
  [InlineData("<a><b><c>]\U000E0100]>")]
  public void TestCDataEndInMessageStaysInEvent(string message)
  {
    using StringWriter writer = new();
    LoggingEventData evt = CreateBaseEvent();
    evt.Message = message;

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    XmlDocument document = new();
    document.LoadXml($"<events>{writer}</events>");
    // net462 writes no prefix before ActivateOptions, see CreateEventNode
    Assert.Equal(message, document.SelectSingleNode("//*[local-name()='message']")!.InnerText);
  }

  [Fact]
  public void TestIllegalCharacterMasking()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    evt.Message = "This is a masked char->\uFFFF";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("This is a masked char-&gt;?");

    Assert.Equal(expected, writer.ToString());
  }

  [Fact]
  public void TestCdataEscaping1()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "&&&&&&&Escape this ]]>. End here.";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[&&&&&&&Escape this ]]>]]<![CDATA[>. End here.]]>");

    Assert.Equal(expected, writer.ToString());
  }

  [Fact]
  public void TestCdataEscaping2()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "&&&&&&&Escape the end ]]>";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[&&&&&&&Escape the end ]]>]]&gt;");

    Assert.Equal(expected, writer.ToString());
  }

  [Fact]
  public void TestCdataEscaping3()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "]]>&&&&&&&Escape the begining";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[]]>]]<![CDATA[>&&&&&&&Escape the begining]]>");

    Assert.Equal(expected, writer.ToString());
  }

  [Fact]
  public void TestBase64EventLogging()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    layout.Base64EncodeMessage = true;
    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("VGVzdCBtZXNzYWdl");

    Assert.Equal(expected, writer.ToString());
  }

  [Fact]
  public void TestPropertyEventLogging()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property1"] = "prop1";

    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Logger.Log(new LoggingEvent(evt));

    string expected = CreateEventNode("Property1", "prop1");

    Assert.Equal(expected, stringAppender.GetString());
  }

  [Fact]
  public void TestBase64PropertyEventLogging()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property1"] = "prop1";

    XmlLayout layout = new() { Base64EncodeProperties = true };
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Logger.Log(new LoggingEvent(evt));

    string expected = CreateEventNode("Property1", "cHJvcDE=");

    Assert.Equal(expected, stringAppender.GetString());
  }

  [Fact]
  public void TestPropertyCharacterEscaping()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property1"] = "prop1 \"quoted\"";

    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Logger.Log(new LoggingEvent(evt));

    string expected = CreateEventNode("Property1", "prop1 &quot;quoted&quot;");

    Assert.Equal(expected, stringAppender.GetString());
  }

  [Fact]
  public void TestPropertyIllegalCharacterMasking()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property1"] = "mask this ->\uFFFF";

    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Logger.Log(new LoggingEvent(evt));

    string expected = CreateEventNode("Property1", "mask this -&gt;?");

    Assert.Equal(expected, stringAppender.GetString());
  }

  [Fact]
  public void TestPropertyIllegalCharacterMaskingInName()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property\uFFFF"] = "mask this ->\uFFFF";

    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Logger.Log(new LoggingEvent(evt));

    string expected = CreateEventNode("Property?", "mask this -&gt;?");

    Assert.Equal(expected, stringAppender.GetString());
  }

  [Fact]
  public void BracketsInStackTracesKeepLogWellFormed()
  {
    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestLogger");

    void Bar(int foo)
    {
      try
      {
        throw null!;
      }
      catch (Exception ex) when (ex is not null)
      {
        log1.Error($"Error {foo}", ex);
      }
    }

    Bar(42);

    // really only asserts there is no exception
    XmlDocument loggedDoc = new();
    loggedDoc.LoadXml(stringAppender.GetString());
  }

  [Fact]
  public void BracketsInStackTracesAreEscapedProperly()
  {
    XmlLayout layout = new();
    StringAppender stringAppender = new() { Layout = layout };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);
    ILog log1 = LogManager.GetLogger(rep.Name, "TestLogger");

    void Bar(int foo)
    {
      try
      {
        throw null!;
      }
      catch (Exception ex) when (ex is not null)
      {
        log1.Error($"Error {foo}", ex);
      }
    }

    Bar(42);

#if NETCOREAPP
    const string nodeName = "log4net:exception";
#else
    const string nodeName = "exception";
#endif

    string log = stringAppender.GetString();
    int startOfExceptionText = log.IndexOf("<" + nodeName + ">", StringComparison.InvariantCulture) + nodeName.Length + 2;
    int endOfExceptionText = log.IndexOf("</" + nodeName + ">", StringComparison.InvariantCulture);
    string sub = log.Substring(startOfExceptionText, endOfExceptionText - startOfExceptionText);
    if (sub.StartsWith("<![CDATA["))
    {
      Assert.EndsWith("]]>", sub, StringComparison.Ordinal);
    }
    else
    {
      Assert.DoesNotContain("<", sub, StringComparison.Ordinal);
      Assert.DoesNotContain(">", sub, StringComparison.Ordinal);
    }
  }

  /// <summary>
  /// Tests the serialization of invalid characters in the Properties dictionary
  /// </summary>
  [Fact]
  public void InvalidCharacterTest()
  {
    StringAppender stringAppender = new() { Layout = new XmlLayout() };

    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(repository, stringAppender);
    ILog log = LogManager.GetLogger(repository.Name, "TestLogger");

    Log();

    string logEventXml = stringAppender.GetString();
    Assert.Contains("us?er", logEventXml, StringComparison.Ordinal);
    Assert.Contains("A?B", logEventXml, StringComparison.Ordinal);
    Assert.Contains("Log?ger", logEventXml, StringComparison.Ordinal);
    Assert.Contains("Thread?Name", logEventXml, StringComparison.Ordinal);
    Assert.Contains("Do?main", logEventXml, StringComparison.Ordinal);
    Assert.Contains("Ident?ity", logEventXml, StringComparison.Ordinal);
    Assert.Contains("User?Name", logEventXml, StringComparison.Ordinal);
    Assert.Contains("Mess?age", logEventXml, StringComparison.Ordinal);
    Assert.Contains("oh?my", logEventXml, StringComparison.Ordinal);

    void Log()
    {
      // Build a LoggingEvent with an XML invalid character in a property value
      LoggingEventData data = new()
      {
        LoggerName = "Log\u0001ger",
        Level = Level.Info,
        TimeStampUtc = DateTime.UtcNow,
        ThreadName = "Thread\u0001Name",
        Domain = "Do\u0001main",
        Identity = "Ident\u0001ity",
        UserName = "User\u0001Name",
        Message = "Mess\u0001age",
        ExceptionString = "oh\u0001my",
        Properties = new()
      };

      // Value contains U+0001 which is illegal in XML 1.0
      data.Properties["us\u0001er"] = "A\u0001B";

      // Log the event
      log.Logger.Log(new(null, repository, data));
    }
  }

  /// <summary>
  /// A parser turns a literal CR or CR LF into LF, so each CR and LF is a character reference,
  /// and the message reads back exactly.
  /// </summary>
  [Theory]
  [InlineData("a\nb", "a&#xA;b")] // Lf
  [InlineData("a\rb", "a&#xD;b")] // LoneCr
  [InlineData("a\n", "a&#xA;")] // TrailingLf
  [InlineData("a\r", "a&#xD;")] // TrailingCr
  [InlineData("a\r\nb", "a&#xD;&#xA;b")] // CrLf
  [InlineData("a\r\r\nb", "a&#xD;&#xD;&#xA;b")] // CrCrLf
  [InlineData("a]]>\rb", "a]]&gt;&#xD;b")] // CrAfterCdataEnd
  public void LineBreaksInAMessageAreCharacterReferences(string message, string expected)
  {
    string record = FormatMessage(message);

    Assert.Equal(CreateEventNode(expected), record);
    Assert.Equal(message, XmlRecords.ElementText(record, "message"));
  }

  /// <summary>
  /// A CDATA section cannot hold a character reference, so markup with a line break is escaped instead.
  /// </summary>
  [Fact]
  public void MarkupWithALineBreakIsEscapedNotCdata()
  {
    const string message = "<a><b><c>&\n</c></b></a>";

    string record = FormatMessage(message);

    Assert.Equal(CreateEventNode("&lt;a&gt;&lt;b&gt;&lt;c&gt;&amp;&#xA;&lt;/c&gt;&lt;/b&gt;&lt;/a&gt;"), record);
    Assert.Equal(message, XmlRecords.ElementText(record, "message"));
  }

  /// <summary>
  /// Markup without a line break keeps its CDATA section.
  /// </summary>
  [Fact]
  public void MarkupWithoutALineBreakKeepsCdata()
    => Assert.Equal(CreateEventNode("<![CDATA[<a><b><c></c></b></a>]]>"), FormatMessage("<a><b><c></c></b></a>"));

  /// <summary>
  /// A multi-line exception text reads back with its CR LF line ends.
  /// </summary>
  [Fact]
  public void ExceptionTextKeepsItsLineEnds()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.ExceptionString = "System.Exception: boom\r\n   at A.B()\r\n   at C.D()";
    using StringWriter writer = new();

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    string record = writer.ToString();
    Assert.Equal("System.Exception: boom&#xD;&#xA;   at A.B()&#xD;&#xA;   at C.D()",
      XmlRecords.RawContent(record, "exception"));
    Assert.Equal(evt.ExceptionString, XmlRecords.ElementText(record, "exception"));
  }

  /// <summary>
  /// A tab in an attribute is a character reference, since a parser reads a literal one back as a space.
  /// </summary>
  [Theory]
  [InlineData("alice\tadmin", "alice&#x9;admin")] // TabInTheMiddle
  [InlineData("\ta\t\tb\t", "&#x9;a&#x9;&#x9;b&#x9;")] // LeadingDoubledAndTrailingTabs
  public void ATabInAPropertyReadsBackExactly(string text, string expected)
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties![text] = text;
    StringAppender stringAppender = new() { Layout = new XmlLayout() };
    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(repository, stringAppender);

    LogManager.GetLogger(repository.Name, "TestLogger").Logger.Log(new LoggingEvent(evt));

    string record = stringAppender.GetString();
    Assert.Equal(CreateEventNode(expected, expected), record);
    Assert.Equal(new[] { text }, XmlRecords.AttributeValues(record, "name"));
    Assert.Equal(new[] { text }, XmlRecords.AttributeValues(record, "value"));
  }

  /// <summary>
  /// A tab in the identity reads back as a tab.
  /// </summary>
  [Fact]
  public void ATabInTheIdentityReadsBackExactly()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Identity = "alice\tadmin";
    using StringWriter writer = new();

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    string record = writer.ToString();
    Assert.Contains(" identity=\"alice&#x9;admin\" ", record, StringComparison.Ordinal);
    Assert.Equal(new[] { "alice\tadmin" }, XmlRecords.AttributeValues(record, "identity"));
  }

  private string FormatMessage(string message)
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Message = message;
    using StringWriter writer = new();
    new XmlLayout().Format(writer, new LoggingEvent(evt));
    return writer.ToString();
  }
}