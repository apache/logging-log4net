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
using System.Globalization;
#if NET462_OR_GREATER
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
#endif
using log4net.Core;
using log4net.Util;
using Xunit;

namespace log4net.Tests.Core;

public sealed class LoggingEventTest
{
  /// <summary>
  /// Without a repository the exception is rendered with its own <c>ToString()</c>, which may throw.
  /// </summary>
  [Fact]
  public void ExceptionStringWithoutRepositoryFallsBackWhenTheExceptionCannotRender()
    => Assert.Equal("log4net.Tests.Util.UnrenderableException: <Exception while rendering exception: System.InvalidOperationException>",
      new LoggingEvent(null, null, "logger", Level.Error, "message", new Util.UnrenderableException())
      .GetExceptionString());

  // net8 deprecates BinaryFormatter used in testing.
#if NET462_OR_GREATER
  private static readonly DateTime _localTime
    = new(2000, 7, 1, 0, 0, 0, 0, CultureInfo.InvariantCulture.Calendar, DateTimeKind.Local);

  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2300:Do not use insecure deserializer BinaryFormatter")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2301:Do not use insecure deserializer BinaryFormatter")]
  public void SerializeDeserialize_BinaryFormatter()
  {
    DateTime timestamp = _localTime.ToUniversalTime();
    LoggingEvent ev = new(new()
    {
      LoggerName = "aLogger",
      Level = Level.Log4Net_Debug,
      Message = "aMessage",
      ThreadName = "aThread",
      TimeStampUtc = timestamp,
      LocationInfo = new LocationInfo(GetType()),
      UserName = "aUser",
      Identity = "anIdentity",
      ExceptionString = "anException",
      Domain = "aDomain",
      Properties = new PropertiesDictionary { ["foo"] = "bar" },
    });

    BinaryFormatter formatter = new();
    using MemoryStream stream = new();
    formatter.Serialize(stream, ev);
    stream.Position = 0;
    LoggingEvent ev2 = (LoggingEvent)formatter.Deserialize(stream);

    Assert.Equal("aLogger", ev2.LoggerName);
    Assert.Equal(Level.Log4Net_Debug, ev2.Level);
    Assert.Null(ev2.MessageObject);
    Assert.Equal("aMessage", ev2.RenderedMessage);
    Assert.Equal("aThread", ev2.ThreadName);
    Assert.Equal(timestamp, ev2.TimeStampUtc);
    Assert.NotNull(ev2.LocationInfo);
    Assert.Equal("System.RuntimeMethodHandle", ev2.LocationInfo.ClassName);
    Assert.Equal("InvokeMethod", ev2.LocationInfo.MethodName);
    Assert.Null(ev2.LocationInfo.FileName);
    Assert.Equal("0", ev2.LocationInfo.LineNumber);
    Assert.Equal("aUser", ev2.UserName);
    Assert.Equal("anIdentity", ev2.Identity);
    Assert.Null(ev2.ExceptionObject);
    Assert.Equal("anException", ev2.GetExceptionString());
    Assert.Equal("aDomain", ev2.Domain);
    Assert.Single(ev.Properties);
    Assert.Equal("bar", ev2.Properties["foo"]);
  }

  /// <summary>
  /// Loads and validates the cached serialized v2 event data from the log4net2-SerializeEvent directory.
  /// </summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2300:Do not use insecure deserializer BinaryFormatter")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2301:Do not use insecure deserializer BinaryFormatter")]
  public void DeserializeV2()
  {
    const string datPath = @"..\..\..\..\integration-testing\log4net2-SerializeEvent\SerializeV2Event.dat";
    using Stream stream = File.OpenRead(datPath);
    BinaryFormatter formatter = new();
    LoggingEvent ev = (LoggingEvent)formatter.Deserialize(stream);
    Assert.NotNull(ev);

    Assert.Equal("aLogger", ev.LoggerName);
    Assert.Equal(Level.Log4Net_Debug, ev.Level);
    Assert.Null(ev.MessageObject);
    Assert.Equal("aMessage", ev.RenderedMessage);
    Assert.Equal("aThread", ev.ThreadName);
    Assert.NotNull(ev.LocationInfo);
    Assert.Equal("?", ev.LocationInfo.ClassName);
    Assert.Equal("?", ev.LocationInfo.MethodName);
    Assert.Equal("?", ev.LocationInfo.FileName);
    Assert.Equal("?", ev.LocationInfo.LineNumber);
    Assert.Equal("aUser", ev.UserName);
    Assert.Equal("anIdentity", ev.Identity);
    Assert.Null(ev.ExceptionObject);
    Assert.Equal("anException", ev.GetExceptionString());
    Assert.Equal("aDomain", ev.Domain);
    Assert.Single(ev.Properties);
    Assert.Equal("bar", ev.Properties["foo"]);
    Assert.Equal(_localTime.ToUniversalTime(), ev.TimeStampUtc);
  }
#endif // NET462_OR_GREATER

  /// <summary>
  /// Tests <c>LoggingEvent.ReviseThreadName</c>, which is not publicly visible.
  /// </summary>
  [Fact]
  public void ReviseThreadNameTest()
  {
    Assert.Equal("PoolBoy", ReviseThreadName("PoolBoy"));
    AssertIsCurrentThreadId(ReviseThreadName(null));
    AssertIsCurrentThreadId(ReviseThreadName(string.Empty));
    AssertIsCurrentThreadId(ReviseThreadName(".NET ThreadPool Worker"));
    AssertIsCurrentThreadId(ReviseThreadName(".NET TP Worker"));
    AssertIsCurrentThreadId(ReviseThreadName(".NET Long Running Task"));

    static string ReviseThreadName(string? name)
    {
      return typeof(LoggingEvent).Invoke<string>(nameof(ReviseThreadName), [name]);
    }

    static void AssertIsCurrentThreadId(string name)
      => Assert.Equal(name, SystemInfo.CurrentThreadId.ToString(CultureInfo.InvariantCulture));
  }

  [Fact]
  public void UserNameTest()
  {
    string expectedUserName = Environment.OSVersion.Platform == PlatformID.Win32NT
      ? @$"{Environment.UserDomainName}\{Environment.UserName}"
      : Environment.UserName;
    LoggingEvent sut = new();
    Assert.Equal(expectedUserName, sut.UserName);
  }
}