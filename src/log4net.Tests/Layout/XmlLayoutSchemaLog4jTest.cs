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

using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender;
using Xunit;

namespace log4net.Tests.Layout
{
  /// <summary>
  /// Tests for <see cref="XmlLayoutSchemaLog4J"/>
  /// </summary>
  public class XmlLayoutSchemaLog4JTest
  {
    /// <summary>
    /// Tests a regression from 3.0.0 (log4j:data instead of log4j:throwable)
    /// </summary>
    [Fact]
    public void LogExceptionTest()
    {
      StringAppender stringAppender = new() { Layout = new XmlLayoutSchemaLog4J() };

      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      BasicConfigurator.Configure(repository, stringAppender);
      ILog log = LogManager.GetLogger(repository.Name, "TestLogger");
      
      ThrowAndLog(42);

      string logEventXml = stringAppender.GetString();
      Assert.Contains("log4j:throwable", logEventXml, StringComparison.Ordinal);
      
      void ThrowAndLog(int foo)
      {
        try
        {
          throw new TimeoutException();
        }
        catch (TimeoutException ex)
        {
          log.Error($"Error {foo}", ex);
        }
      }
    }
    
    /// <summary>
    /// Tests the serialization of invalid characters in the Properties dictionary
    /// </summary>
    [Fact]
    public void InvalidCharacterTest()
    {
      StringAppender stringAppender = new() { Layout = new XmlLayoutSchemaLog4J() };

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
    /// Message, NDC and throwable keep their CR LF line ends as character references.
    /// </summary>
    [Theory]
    [InlineData("NDC")]
    [InlineData("message")]
    [InlineData("throwable")]
    public void LineEndsInElementTextReadBackExactly(string element)
    {
      StringAppender stringAppender = new() { Layout = new XmlLayoutSchemaLog4J() };
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      BasicConfigurator.Configure(repository, stringAppender);
      ILog log = LogManager.GetLogger(repository.Name, "TestLogger");
      LoggingEventData data = new()
      {
        LoggerName = "TestLogger",
        Level = Level.Info,
        TimeStampUtc = DateTime.UtcNow,
        Message = "a\r\nb",
        ExceptionString = "a\r\nb",
        Properties = new()
      };
      data.Properties["NDC"] = "a\r\nb";

      log.Logger.Log(new(null, repository, data));

      string record = stringAppender.GetString();
      Assert.Equal("a&#xD;&#xA;b", XmlRecords.RawContent(record, element));
      Assert.Equal("a\r\nb", XmlRecords.ElementText(record, element));
    }

    /// <summary>
    /// A tab in a property name, a property value and the identity reads back as a tab.
    /// </summary>
    [Fact]
    public void ATabInAnAttributeReadsBackExactly()
    {
      StringAppender stringAppender = new() { Layout = new XmlLayoutSchemaLog4J() };
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      BasicConfigurator.Configure(repository, stringAppender);
      ILog log = LogManager.GetLogger(repository.Name, "TestLogger");
      LoggingEventData data = new()
      {
        LoggerName = "TestLogger",
        Level = Level.Info,
        TimeStampUtc = DateTime.UtcNow,
        Message = "message",
        Identity = "alice\tadmin",
        Properties = new()
      };
      data.Properties["alice\tadmin"] = "alice\tadmin";

      log.Logger.Log(new(null, repository, data));

      string record = stringAppender.GetString();
      Assert.Contains("name=\"alice&#x9;admin\" value=\"alice&#x9;admin\"", record, StringComparison.Ordinal);
      Assert.Contains("name=\"log4net:Identity\" value=\"alice&#x9;admin\"", record, StringComparison.Ordinal);
      Assert.Contains("alice\tadmin", XmlRecords.AttributeValues(record, "name"));
      Assert.Equal(2, XmlRecords.AttributeValues(record, "value").Count(value => value == "alice\tadmin"));
    }

    /// <summary>
    /// Formatting leaves the event's properties as they were: the event is shared with other appenders.
    /// </summary>
    [Theory]
    [InlineData(true)] // FixedEvent
    [InlineData(false)] // UnfixedEvent
    public void FormattingLeavesTheEventsPropertiesAlone(bool isFixed)
    {
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      LoggingEvent loggingEvent = isFixed
        ? new(null, repository, CreateData())
        : new(typeof(XmlLayoutSchemaLog4JTest), repository, "TestLogger", Level.Info, "message", null);
      string[] keys = loggingEvent.GetProperties().GetKeys();
      using StringWriter writer = new();

      new XmlLayoutSchemaLog4J().Format(writer, loggingEvent);

      Assert.Equivalent(keys, loggingEvent.GetProperties().GetKeys(), strict: true);
      Assert.Null(loggingEvent.LookupProperty("log4japp"));
    }

    /// <summary>
    /// The translated properties still reach the output.
    /// </summary>
    [Fact]
    public void TheTranslatedPropertiesAreWritten()
    {
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      using StringWriter writer = new();

      new XmlLayoutSchemaLog4J().Format(writer, new(null, repository, CreateData()));

      string record = writer.ToString();
      Assert.Contains("name=\"log4jmachinename\" value=\"host\"", record, StringComparison.Ordinal);
      Assert.Contains("name=\"log4japp\" value=\"domain\"", record, StringComparison.Ordinal);
      Assert.Contains("name=\"log4net:Identity\" value=\"alice\"", record, StringComparison.Ordinal);
      Assert.Contains("name=\"log4net:UserName\" value=\"bob\"", record, StringComparison.Ordinal);
    }

    /// <summary>
    /// A property the event already has wins over the translated value.
    /// </summary>
    [Fact]
    public void AnExistingPropertyWins()
    {
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      LoggingEventData data = CreateData();
      data.Properties!["log4japp"] = "mine";
      using StringWriter writer = new();

      new XmlLayoutSchemaLog4J().Format(writer, new(null, repository, data));

      IEnumerable<string> values = XmlRecords.AttributeValues(writer.ToString(), "value");
      Assert.Contains("mine", values);
      Assert.DoesNotContain("domain", values);
    }

    /// <summary>
    /// An empty identity is not translated.
    /// </summary>
    [Fact]
    public void AnEmptyValueIsNotTranslated()
    {
      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      LoggingEventData data = CreateData();
      data.Identity = "";
      using StringWriter writer = new();

      new XmlLayoutSchemaLog4J().Format(writer, new(null, repository, data));

      Assert.DoesNotContain(LoggingEvent.IdentityProperty, XmlRecords.AttributeValues(writer.ToString(), "name"));
    }

    private static LoggingEventData CreateData() => new()
    {
      LoggerName = "TestLogger",
      Level = Level.Info,
      TimeStampUtc = DateTime.UtcNow,
      Message = "message",
      Domain = "domain",
      Identity = "alice",
      UserName = "bob",
      Properties = new() { [LoggingEvent.HostNameProperty] = "host" }
    };
  }
}