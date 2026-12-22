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

using NUnit.Framework;
using System.Globalization;

namespace log4net.Tests.Layout;

[TestFixture]
public sealed class XmlLayoutTest
{
  private CultureInfo? _currentCulture;
  private CultureInfo? _currentUiCulture;

  [SetUp]
  public void SetUp()
  {
    // set correct thread culture
    _currentCulture = System.Threading.Thread.CurrentThread.CurrentCulture;
    _currentUiCulture = System.Threading.Thread.CurrentThread.CurrentUICulture;
    System.Threading.Thread.CurrentThread.CurrentCulture = System.Threading.Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;
  }

  [TearDown]
  public void TearDown()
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

  [Test]
  public void TestBasicEventLogging()
  {
    using TextWriter writer = new StringWriter();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("Test message");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  /// <summary>
  /// Verifies that the message stays in its event through the writer of the current target.
  /// A real marker followed by a combining mark is missed by a linguistic search, and then
  /// throws only on net462: XmlWriter.Create splits the section itself on the other targets.
  /// </summary>
  [TestCase("<a><b><c>]\u00AD]>")]
  [TestCase("]]>\u0301<<<<<<<<<<")]
  [TestCase("<a><b><c>]\U000E0020]>")]
  [TestCase("<a><b><c>]\U000E0100]>")]
  public void TestCDataEndInMessageStaysInEvent(string message)
  {
    using StringWriter writer = new();
    LoggingEventData evt = CreateBaseEvent();
    evt.Message = message;

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    XmlDocument document = new();
    document.LoadXml($"<events>{writer}</events>");
    // net462 writes no prefix before ActivateOptions, see CreateEventNode
    Assert.That(document.SelectSingleNode("//*[local-name()='message']")!.InnerText, Is.EqualTo(message));
  }

  [Test]
  public void TestIllegalCharacterMasking()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    evt.Message = "This is a masked char->\uFFFF";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("This is a masked char-&gt;?");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  [Test]
  public void TestCdataEscaping1()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "&&&&&&&Escape this ]]>. End here.";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[&&&&&&&Escape this ]]>]]<![CDATA[>. End here.]]>");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  [Test]
  public void TestCdataEscaping2()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "&&&&&&&Escape the end ]]>";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[&&&&&&&Escape the end ]]>]]&gt;");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  [Test]
  public void TestCdataEscaping3()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    //The &'s trigger the use of a cdata block
    evt.Message = "]]>&&&&&&&Escape the begining";

    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("<![CDATA[]]>]]<![CDATA[>&&&&&&&Escape the begining]]>");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  [Test]
  public void TestBase64EventLogging()
  {
    using StringWriter writer = new();
    XmlLayout layout = new();
    LoggingEventData evt = CreateBaseEvent();

    layout.Base64EncodeMessage = true;
    layout.Format(writer, new LoggingEvent(evt));

    string expected = CreateEventNode("VGVzdCBtZXNzYWdl");

    Assert.That(writer.ToString(), Is.EqualTo(expected));
  }

  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(expected));
  }

  /// <summary>
  /// A properties dictionary as a property value is written like other dictionaries.
  /// </summary>
  [Test]
  public void APropertiesDictionaryValueIsWrittenLikeOtherDictionaries()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["transfer"] = new PropertiesDictionary { ["payee"] = new[] { "carol", "dave" } };

    StringAppender stringAppender = new() { Layout = new XmlLayout() };
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    LogManager.GetLogger(rep.Name, "TestLogger").Logger.Log(new LoggingEvent(evt));

    Assert.That(stringAppender.GetString(), Is.EqualTo(CreateEventNode("transfer", "{payee=String[] {carol, dave}}")));
  }

  /// <summary>
  /// UTF-8 has no bytes for an unpaired surrogate, so the base64 text held U+FFFD for each and
  /// different values decoded to the same text.
  /// </summary>
  [TestCase(0xd83d, "Y3V0IFx1ZDgzZA==")]
  [TestCase(0xde00, "Y3V0IFx1ZGUwMA==")]
  public void Base64MessageKeepsAnUnpairedSurrogateAsItsEscape(int surrogate, string base64)
    // Built here: an attribute argument cannot hold a lone surrogate.
    => Assert.That(FormatBase64Message("cut " + (char)surrogate), Is.EqualTo(CreateEventNode(base64)));

  /// <summary>A valid pair has UTF-8 bytes and is encoded as before.</summary>
  [Test]
  public void Base64MessageKeepsASurrogatePair()
    => Assert.That(FormatBase64Message("\U0001F600"), Is.EqualTo(CreateEventNode("8J+YgA==")));

  /// <summary>A property value keeps an unpaired surrogate too.</summary>
  [TestCase(0xd83d, "Y3V0IFx1ZDgzZA==")]
  [TestCase(0xde00, "Y3V0IFx1ZGUwMA==")]
  public void Base64PropertyKeepsAnUnpairedSurrogateAsItsEscape(int surrogate, string base64)
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties!["Property1"] = "cut " + (char)surrogate;
    StringAppender stringAppender = new() { Layout = new XmlLayout { Base64EncodeProperties = true } };
    // The layout renders a property value only for an event that has a repository.
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    LogManager.GetLogger(rep.Name, "Base64Property").Logger.Log(new LoggingEvent(evt));

    Assert.That(stringAppender.GetString(), Is.EqualTo(CreateEventNode("Property1", base64)));
  }

  private string FormatBase64Message(string message)
  {
    using StringWriter writer = new();
    XmlLayout layout = new() { Base64EncodeMessage = true };
    LoggingEventData evt = CreateBaseEvent();
    evt.Message = message;
    layout.Format(writer, new LoggingEvent(evt));
    return writer.ToString();
  }

  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(expected));
  }

  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(expected));
  }

  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(expected));
  }

  [Test]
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

    Assert.That(stringAppender.GetString(), Is.EqualTo(expected));
  }

  [Test]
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

  [Test]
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
    if (sub.StartsWith("<![CDATA[", StringComparison.Ordinal))
    {
      Assert.That(sub, Does.EndWith("]]>"));
    }
    else
    {
      Assert.That(sub, Does.Not.Contain("<"));
      Assert.That(sub, Does.Not.Contain(">"));
    }
  }

  /// <summary>
  /// Tests the serialization of invalid characters in the Properties dictionary
  /// </summary>
  [Test]
  public void InvalidCharacterTest()
  {
    StringAppender stringAppender = new() { Layout = new XmlLayout() };

    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(repository, stringAppender);
    ILog log = LogManager.GetLogger(repository.Name, "TestLogger");

    Log();

    string logEventXml = stringAppender.GetString();
    Assert.That(logEventXml, Does.Contain("us?er"));
    Assert.That(logEventXml, Does.Contain("A?B"));
    Assert.That(logEventXml, Does.Contain("Log?ger"));
    Assert.That(logEventXml, Does.Contain("Thread?Name"));
    Assert.That(logEventXml, Does.Contain("Do?main"));
    Assert.That(logEventXml, Does.Contain("Ident?ity"));
    Assert.That(logEventXml, Does.Contain("User?Name"));
    Assert.That(logEventXml, Does.Contain("Mess?age"));
    Assert.That(logEventXml, Does.Contain("oh?my"));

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
  [TestCase("a\nb", "a&#xA;b", TestName = "Lf")]
  [TestCase("a\rb", "a&#xD;b", TestName = "LoneCr")]
  [TestCase("a\n", "a&#xA;", TestName = "TrailingLf")]
  [TestCase("a\r", "a&#xD;", TestName = "TrailingCr")]
  [TestCase("a\r\nb", "a&#xD;&#xA;b", TestName = "CrLf")]
  [TestCase("a\r\r\nb", "a&#xD;&#xD;&#xA;b", TestName = "CrCrLf")]
  [TestCase("a]]>\rb", "a]]&gt;&#xD;b", TestName = "CrAfterCdataEnd")]
  public void LineBreaksInAMessageAreCharacterReferences(string message, string expected)
  {
    string record = FormatMessage(message);

    Assert.That(record, Is.EqualTo(CreateEventNode(expected)));
    Assert.That(XmlRecords.ElementText(record, "message"), Is.EqualTo(message));
  }

  /// <summary>
  /// A CDATA section cannot hold a character reference, so markup with a line break is escaped instead.
  /// </summary>
  [Test]
  public void MarkupWithALineBreakIsEscapedNotCdata()
  {
    const string message = "<a><b><c>&\n</c></b></a>";

    string record = FormatMessage(message);

    Assert.That(record, Is.EqualTo(CreateEventNode("&lt;a&gt;&lt;b&gt;&lt;c&gt;&amp;&#xA;&lt;/c&gt;&lt;/b&gt;&lt;/a&gt;")));
    Assert.That(XmlRecords.ElementText(record, "message"), Is.EqualTo(message));
  }

  /// <summary>
  /// Markup without a line break keeps its CDATA section.
  /// </summary>
  [Test]
  public void MarkupWithoutALineBreakKeepsCdata()
    => Assert.That(FormatMessage("<a><b><c></c></b></a>"), Is.EqualTo(CreateEventNode("<![CDATA[<a><b><c></c></b></a>]]>")));

  /// <summary>
  /// A multi-line exception text reads back with its CR LF line ends.
  /// </summary>
  [Test]
  public void ExceptionTextKeepsItsLineEnds()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.ExceptionString = "System.Exception: boom\r\n   at A.B()\r\n   at C.D()";
    using StringWriter writer = new();

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    string record = writer.ToString();
    Assert.That(XmlRecords.RawContent(record, "exception"),
      Is.EqualTo("System.Exception: boom&#xD;&#xA;   at A.B()&#xD;&#xA;   at C.D()"));
    Assert.That(XmlRecords.ElementText(record, "exception"), Is.EqualTo(evt.ExceptionString));
  }

  /// <summary>
  /// A tab in an attribute is a character reference, since a parser reads a literal one back as a space.
  /// </summary>
  [TestCase("alice\tadmin", "alice&#x9;admin", TestName = "TabInTheMiddle")]
  [TestCase("\ta\t\tb\t", "&#x9;a&#x9;&#x9;b&#x9;", TestName = "LeadingDoubledAndTrailingTabs")]
  public void ATabInAPropertyReadsBackExactly(string text, string expected)
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Properties![text] = text;
    StringAppender stringAppender = new() { Layout = new XmlLayout() };
    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(repository, stringAppender);

    LogManager.GetLogger(repository.Name, "TestLogger").Logger.Log(new LoggingEvent(evt));

    string record = stringAppender.GetString();
    Assert.That(record, Is.EqualTo(CreateEventNode(expected, expected)));
    Assert.That(XmlRecords.AttributeValues(record, "name"), Is.EqualTo(new[] { text }));
    Assert.That(XmlRecords.AttributeValues(record, "value"), Is.EqualTo(new[] { text }));
  }

  /// <summary>
  /// A tab in the identity reads back as a tab.
  /// </summary>
  [Test]
  public void ATabInTheIdentityReadsBackExactly()
  {
    LoggingEventData evt = CreateBaseEvent();
    evt.Identity = "alice\tadmin";
    using StringWriter writer = new();

    new XmlLayout().Format(writer, new LoggingEvent(evt));

    string record = writer.ToString();
    Assert.That(record, Contains.Substring(" identity=\"alice&#x9;admin\" ").Using(StringComparison.Ordinal));
    Assert.That(XmlRecords.AttributeValues(record, "identity"), Is.EqualTo(new[] { "alice\tadmin" }));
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