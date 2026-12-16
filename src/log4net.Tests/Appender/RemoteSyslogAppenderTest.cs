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
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using log4net.Appender;
using log4net.Appender.Internal;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using log4net.Util;
using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="RemoteSyslogAppender"/>
/// </summary>
public sealed class RemoteSyslogAppenderTest
{
  private sealed class RemoteAppender : RemoteSyslogAppender
  {
    /// <summary>
    /// Mock
    /// </summary>
    internal UdpMock Mock { get; } = new();

    /// <inheritdoc/>
    protected override IUdpConnection CreateUdpConnection() => Mock;

    /// <summary>The socket the base class would have opened.</summary>
    internal System.Net.Sockets.UdpClient? InheritedClient => Client;
  }

  private const int FlushTimeoutMillis = 30_000;

  /// <summary>A configured encoding changes nothing: the appender has already escaped the content.</summary>
  [Fact]
  public void AConfiguredEncodingLeavesTheEscapesAlone()
  {
    List<byte[]> sentBytes = ExecuteAppend("a\uff1cb", encoding: Encoding.GetEncoding("iso-8859-1"));

    Assert.Equal(@"<14>TestDomain: INFO  - a\uff1cb", Encoding.ASCII.GetString(sentBytes[0]));
  }

  /// <summary>
  /// Content outside the RFC 3164 range used to be deleted with no marker, so a message written
  /// in a non-Latin script reached the audit trail empty.
  /// </summary>
  [Fact]
  public void NonAsciiContentIsEscapedAndNotDeleted()
  {
    List<byte[]> sentBytes = ExecuteAppend("Sch\u00f6nwetter \u4f60\u597d");

    Assert.Single(sentBytes);
    Assert.Equal(@"<14>TestDomain: INFO  - Sch\u00f6nwetter \u4f60\u597d",
      Encoding.ASCII.GetString(sentBytes[0]));
  }

  /// <summary>
  /// A datagram over the limit is rejected by the socket, which used to cost the whole record.
  /// </summary>
  [Fact]
  public void AnOversizeRecordIsTruncatedInsteadOfLost()
  {
    List<byte[]> sentBytes = [];
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => sentBytes = ExecuteAppend(new string('a', 1000), maxDatagramSize: 512));

    Assert.Single(sentBytes);
    Assert.Equal(512, sentBytes[0].Length);
    Assert.EndsWith("...[truncated]", Encoding.ASCII.GetString(sentBytes[0]), StringComparison.Ordinal);
  }

  /// <summary>A control character other than CR or LF was dropped as well.</summary>
  [Fact]
  public void OtherControlCharactersAreEscaped()
  {
    List<byte[]> sentBytes = ExecuteAppend("a\tb");

    Assert.Single(sentBytes);
    Assert.Equal(@"<14>TestDomain: INFO  - a\u0009b", Encoding.ASCII.GetString(sentBytes[0]));
  }

  /// <summary>Bounded, so an unreachable server cannot grow the queue without limit.</summary>
  [Fact]
  public void SendQueueSizeDefaultsTo500()
    => Assert.Equal(500, new RemoteSyslogAppender().SendQueueSize);

  /// <summary>The longest a logging call waits when the queue is full.</summary>
  [Fact]
  public void EnqueueTimeoutMillisDefaultsTo5000()
    => Assert.Equal(5_000, new RemoteSyslogAppender().EnqueueTimeoutMillis);

  /// <summary>A queue with no room for anything cannot work.</summary>
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void SendQueueSizeRejectsValuesThatAreNotPositive(int value)
    => Assert.Throws<ArgumentOutOfRangeException>(() => new RemoteSyslogAppender().SendQueueSize = value);

  /// <summary>0 is allowed and never waits, a negative wait is meaningless.</summary>
  [Fact]
  public void EnqueueTimeoutMillisRejectsANegativeValue()
    => Assert.Throws<ArgumentOutOfRangeException>(() => new RemoteSyslogAppender().EnqueueTimeoutMillis = -1);

  /// <summary>
  /// This appender sends through the connection its pump owns, so the inherited one would be a
  /// second socket, holding a second binding of LocalPort, that nothing ever uses.
  /// </summary>
  [Fact]
  public void TheInheritedSocketIsNotOpened()
  {
    RemoteAppender appender = new()
    {
      RemoteAddress = new System.Net.IPAddress([127, 0, 0, 1]),
      Layout = new PatternLayout("%message")
    };
    appender.ActivateOptions();
    try
    {
      Assert.Null(appender.InheritedClient);
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>
  /// Connecting happens outside the send loop, so a failure there used to fault the pump with
  /// nobody watching and every later event queued behind a sender that was gone.
  /// </summary>
  [Fact]
  public void AConnectFailureIsReported()
  {
    RecordingErrorHandler errorHandler = new();
    RemoteAppender appender = new()
    {
      RemoteAddress = new System.Net.IPAddress([127, 0, 0, 1]),
      Layout = new PatternLayout("%message"),
      ErrorHandler = errorHandler
    };
    appender.Mock.ConnectException = new InvalidOperationException("simulated connect failure");

    appender.ActivateOptions();
    appender.Close();

    Assert.Contains(errorHandler.Messages, m => m.IndexOf("Unable to connect to remote syslog", StringComparison.Ordinal) >= 0);
  }

  /// <summary>
  /// Simple Test for the <see cref="RemoteSyslogAppender"/>
  /// </summary>
  /// <remarks>
  /// https://github.com/apache/logging-log4net/issues/255
  /// </remarks>
  [Fact]
  public void RemoteSyslogTest()
  {
    List<byte[]> sentBytes = ExecuteAppend("Test message");
    const string expectedData = @"<14>TestDomain: INFO  - Test message";
    Assert.Single(sentBytes);
    Assert.Equal(expectedData, Encoding.ASCII.GetString(sentBytes[0]));
  }
  
  /// <summary>
  /// Test for the <see cref="RemoteSyslogAppender.NewLineHandling"/>
  /// with <see cref="SyslogNewLineHandling.Escape"/>
  /// </summary>
  /// <remarks>
  /// https://github.com/apache/logging-log4net/issues/274
  /// </remarks>
  [Fact]
  public void RemoteSyslogNewLineHandlingEscapeTest()
  {
    List<byte[]> sentBytes = ExecuteAppend("Test\r\nmessage");
    // ReSharper disable once StringLiteralTypo
    const string expectedData = @"<14>TestDomain: INFO  - Test\r\nmessage";
    Assert.Single(sentBytes);
    Assert.Equal(expectedData, Encoding.ASCII.GetString(sentBytes[0]));
  }
  
  /// <summary>
  /// Test for the <see cref="RemoteSyslogAppender.NewLineHandling"/>
  /// with <see cref="SyslogNewLineHandling.Keep"/>
  /// </summary>
  /// <remarks>
  /// https://github.com/apache/logging-log4net/issues/274
  /// </remarks>
  [Fact]
  public void RemoteSyslogNewLineHandlingKeepTest()
  {
    List<byte[]> sentBytes = ExecuteAppend("Test\r\nmessage",
      SyslogNewLineHandling.Keep);
    // ReSharper disable once StringLiteralTypo
    const string expectedData = "<14>TestDomain: INFO  - Test\r\nmessage";
    Assert.Single(sentBytes);
    Assert.Equal(expectedData, Encoding.ASCII.GetString(sentBytes[0]));
  }
  
  /// <summary>
  /// Test for the <see cref="RemoteSyslogAppender.NewLineHandling"/>
  /// with <see cref="SyslogNewLineHandling.Split"/>
  /// </summary>
  /// <remarks>
  /// https://github.com/apache/logging-log4net/issues/274
  /// </remarks>
  [Fact]
  public void RemoteSyslogNewLineHandlingSplitTest()
  {
    List<byte[]> sentBytes = ExecuteAppend("Test\r\nmessage",
      SyslogNewLineHandling.Split);
    // ReSharper disable once StringLiteralTypo
    Assert.Equal(2, sentBytes.Count);
    const string expectedData0 = "<14>TestDomain: INFO  - Test";
    Assert.Equal(expectedData0, Encoding.ASCII.GetString(sentBytes[0]));
    const string expectedData1 = "<14>TestDomain: message";
    Assert.Equal(expectedData1, Encoding.ASCII.GetString(sentBytes[1]));
  }
  
  /// <summary>
  /// <see cref="SyslogNewLineHandling.Split"/> takes an LF CR pair as one break, and a trailing break
  /// sends no empty record.
  /// </summary>
  [Theory]
  [InlineData("Test\r", 1)] // TrailingCr
  [InlineData("Test\n\rmessage", 2)] // LfCrPair
  public void SplitTakesAPairAsOneBreak(string message, int records)
    => Assert.Equal(records, ExecuteAppend(message, SyslogNewLineHandling.Split).Count);

  /// <summary>
  /// An undefined value set after activation escapes CR and LF instead of dropping them.
  /// </summary>
  [Fact]
  public void AnUndefinedNewLineHandlingSetLaterEscapes()
  {
    List<byte[]> sentBytes = ExecuteAppend("Test\r\nmessage", laterNewLineHandling: (SyslogNewLineHandling)5);
    Assert.Single(sentBytes);
    Assert.Equal(@"<14>TestDomain: INFO  - Test\r\nmessage", Encoding.ASCII.GetString(sentBytes[0]));
  }

  /// <summary>
  /// The Identity becomes the TAG of the record. A control character in it would end the record,
  /// so that the rest is read as a second record with its own facility and severity.
  /// </summary>
  [Fact]
  public void IdentityCannotSplitTheRecord()
  {
    List<byte[]> sentBytes = [];
    // The malformed Identity is reported, which is expected here and should not clutter the output.
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => sentBytes = ExecuteAppend("Test message", identity: "app\r\n<34>sshd"));

    Assert.Single(sentBytes);
    const string expectedData = "<14>app<34>sshd: INFO  - Test message";
    Assert.Equal(expectedData, Encoding.ASCII.GetString(sentBytes[0]));
  }

  /// <summary>
  /// Removing the characters is not enough on its own: a malformed structural identifier is a
  /// configuration error and has to be reported rather than quietly repaired.
  /// </summary>
  [Fact]
  public void IdentityWithControlCharactersIsReported()
  {
    List<LogLog> messages = [];
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      ExecuteAppend("Test message", identity: "app\r\n<34>sshd");
    });

    Assert.Contains(messages.ConvertAll(m => m.Message),
      item => item.IndexOf("Identity of appender", StringComparison.Ordinal) >= 0);
  }

  /// <summary>
  /// An Identity without control characters has to reach the record untouched, including a space,
  /// which the application friendly name used by default may well contain.
  /// </summary>
  [Fact]
  public void IdentityWithoutControlCharactersIsUnchangedAndNotReported()
  {
    List<LogLog> messages = [];
    List<byte[]> sentBytes = [];
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      sentBytes = ExecuteAppend("Test message", identity: "My App");
    });

    Assert.Single(sentBytes);
    const string expectedData = "<14>My App: INFO  - Test message";
    Assert.Equal(expectedData, Encoding.ASCII.GetString(sentBytes[0]));
    Assert.DoesNotContain(messages.ConvertAll(m => m.Message), item => item.IndexOf("Identity of appender", StringComparison.Ordinal) >= 0);
  }

  /// <summary>
  /// A socket error may belong to an earlier datagram, so the record is sent once more and the error reported.
  /// </summary>
  [Fact]
  public void ASocketErrorIsAnsweredWithOneMoreSend()
  {
    RecordingErrorHandler errorHandler = new();
    RemoteAppender appender = CreateMockAppender(errorHandler, new SocketException((int)SocketError.ConnectionRefused));

    appender.DoAppend(CreateEvent("record"));
    appender.Close();

    Assert.Single(appender.Mock.Sent);
    Assert.Equal(new[] { SentAgainMessage }, errorHandler.Messages);
  }

  /// <summary>
  /// A second error loses the record: it is counted, as any failed send. In a burst it can be the
  /// error of another datagram.
  /// </summary>
  [Fact]
  public void ASecondSocketErrorLosesTheRecord()
  {
    RecordingErrorHandler errorHandler = new();
    RemoteAppender appender = CreateMockAppender(errorHandler,
      new SocketException((int)SocketError.ConnectionRefused), new SocketException((int)SocketError.ConnectionRefused));

    appender.DoAppend(CreateEvent("record"));
    appender.Close();

    Assert.Empty(appender.Mock.Sent);
    Assert.Equal(_lostRecordMessages, errorHandler.Messages);
  }

  /// <summary>
  /// Only a socket error can stand for an earlier datagram.
  /// </summary>
  [Fact]
  public void AnotherErrorIsNotAnsweredWithASecondSend()
  {
    RecordingErrorHandler errorHandler = new();
    RemoteAppender appender = CreateMockAppender(errorHandler, new InvalidOperationException("simulated send failure"));

    appender.DoAppend(CreateEvent("record"));
    appender.Close();

    Assert.Empty(appender.Mock.Sent);
    Assert.Equal(_lostRecordMessages, errorHandler.Messages);
  }

  /// <summary>
  /// An error handler that throws while told about the second send must not get the sent record counted as lost.
  /// </summary>
  [Fact]
  public void AThrowingErrorHandlerDoesNotLoseASentRecord()
  {
    ThrowingErrorHandler errorHandler = new();
    RemoteAppender appender = CreateMockAppender(errorHandler, new SocketException((int)SocketError.ConnectionRefused));

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      appender.DoAppend(CreateEvent("record"));
      appender.Close();
    });

    Assert.Single(appender.Mock.Sent);
    Assert.Equal(new[] { SentAgainMessage }, errorHandler.Messages);
  }

  /// <summary>
  /// On Linux the ICMP error of a datagram to a closed port is returned by the next send, which then
  /// transmits nothing. The next record must still arrive.
  /// </summary>
  [Fact]
  public void TheRecordAfterAnIcmpErrorArrives()
  {
    Assert.SkipUnless(RuntimeInformation.IsOSPlatform(OSPlatform.Linux), "Runs only on Linux.");
    int port = ReserveLoopbackPort();
    RecordingErrorHandler errorHandler = new();
    RemoteSyslogAppender appender = new()
    {
      RemoteAddress = IPAddress.Loopback,
      RemotePort = port,
      Layout = new PatternLayout("%message"),
      ErrorHandler = errorHandler
    };
    appender.ActivateOptions();
    try
    {
      appender.DoAppend(CreateEvent("earlier"));
      Assert.True(appender.Flush(FlushTimeoutMillis));
      Socket socket = appender.GetFieldValue<IUdpConnection>("_connection").GetFieldValue<UdpClient>("_client").Client;
      Assert.SkipUnless(socket.Poll(5_000_000, SelectMode.SelectError), "No ICMP error arrived on loopback.");

      using UdpClient collector = new(new IPEndPoint(IPAddress.Loopback, port));
      collector.Client.ReceiveTimeout = FlushTimeoutMillis;
      appender.DoAppend(CreateEvent("next"));
      Assert.True(appender.Flush(FlushTimeoutMillis));

      IPEndPoint? sender = null;
      Assert.EndsWith("next", Encoding.ASCII.GetString(collector.Receive(ref sender)), StringComparison.Ordinal);
    }
    finally
    {
      appender.Close();
    }
  }

  private const string SentAgainMessage = """
    A send to remote syslog 127.0.0.1 on port 514 reported an error,
    possibly for an earlier datagram; sent again.
    """;

  private static readonly string[] _lostRecordMessages =
  [
    "[RemoteSyslogAppender] Failed to send a message.",
    "[RemoteSyslogAppender] 1 message(s) in total were not sent."
  ];

  private static RemoteAppender CreateMockAppender(IErrorHandler errorHandler, params Exception[] sendExceptions)
  {
    RemoteAppender appender = new()
    {
      RemoteAddress = new IPAddress([127, 0, 0, 1]),
      Layout = new PatternLayout("%message"),
      ErrorHandler = errorHandler
    };
    foreach (Exception exception in sendExceptions)
    {
      appender.Mock.SendExceptions.Enqueue(exception);
    }

    appender.ActivateOptions();
    return appender;
  }

  private static LoggingEvent CreateEvent(string message)
    => new(new() { Level = Level.Info, Message = message, LoggerName = "TestLogger" });

  /// <summary>
  /// A loopback port that was free a moment ago, so nothing listens on it.
  /// </summary>
  private static int ReserveLoopbackPort()
  {
    using UdpClient probe = new(new IPEndPoint(IPAddress.Loopback, 0));
    return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
  }

  /// <summary>
  /// Records each message, then throws.
  /// </summary>
  private sealed class ThrowingErrorHandler : IErrorHandler
  {
    internal List<string> Messages { get; } = [];

    /// <inheritdoc/>
    public void Error(string message) => Record(message);

    /// <inheritdoc/>
    public void Error(string message, Exception e) => Record(message);

    /// <inheritdoc/>
    public void Error(string message, Exception? e, ErrorCode errorCode) => Record(message);

    private void Record(string message)
    {
      lock (Messages)
      {
        Messages.Add(message);
      }

      throw new InvalidOperationException("simulated error handler failure");
    }
  }

  private static List<byte[]> ExecuteAppend(string message,
    SyslogNewLineHandling newLineHandling = default,
    string? identity = null,
    int? maxDatagramSize = null,
    Encoding? encoding = null,
    SyslogNewLineHandling? laterNewLineHandling = null)
  {
    System.Net.IPAddress ipAddress = new([127, 0, 0, 1]);
    RemoteAppender appender = new()
    {
      RemoteAddress = ipAddress,
      Layout = new PatternLayout("%-5level - %message"),
      NewLineHandling = newLineHandling,
      Identity = identity is null ? null : new PatternLayout(identity)
    };
    if (maxDatagramSize is int size)
    {
      appender.MaxDatagramSize = size;
    }
    if (encoding is not null)
    {
      appender.Encoding = encoding;
    }
    appender.ActivateOptions();
    if (laterNewLineHandling is SyslogNewLineHandling later)
    {
      appender.NewLineHandling = later;
    }
    LoggingEvent loggingEvent = new(new()
    {
      Level = Level.Info,
      Message = message,
      LoggerName = "TestLogger",
      Domain = "TestDomain",
    });
    appender.DoAppend(loggingEvent);
    Assert.True(appender.Flush(FlushTimeoutMillis));
    appender.Close();
    Assert.Equal((0, ipAddress, 514), appender.Mock.ConnectedTo);
    Assert.True(appender.Mock.WasDisposed);
    return appender.Mock.Sent.Select(item => item.Datagram).ToList();
  }
}