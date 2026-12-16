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
using System.Linq;
using System.Text;
using System.Xml;
using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="UdpAppender"/>
/// </summary>
public sealed class UdpAppenderTest
{
  private const string Marker = "...[truncated]";

  /// <summary>Calls the internal encoder the way <c>Append</c> does.</summary>
  private static byte[] GetDatagramBytes(UdpAppender appender, string message)
    => appender.Invoke<byte[]>(nameof(GetDatagramBytes), [message]);

  /// <summary>A character the encoding cannot carry is escaped, not replaced by a best fit.</summary>
  [Fact]
  public void UnencodableCharactersAreEscaped()
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1 };

    Assert.Equal("a\\uff1cb\u00e4\\ud83d\\ude00",
      latin1.GetString(GetDatagramBytes(appender, "a\uff1cb\u00e4\U0001f600")));
  }

  /// <summary>The escapes count towards the limit. At 513 .NET cuts into one, net462 stops before it.</summary>
  [Theory]
  [InlineData(512)]
  [InlineData(513)]
  public void TruncationCountsTheEscapes(int maxDatagramSize)
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1, MaxDatagramSize = maxDatagramSize };
    appender.ErrorHandler = new RecordingErrorHandler();

    string datagram = latin1.GetString(GetDatagramBytes(appender, new string('\uff1c', 1000)));

    Assert.InRange(datagram.Length, 512, maxDatagramSize);
    Assert.StartsWith(@"\uff1c\uff1c", datagram, StringComparison.Ordinal);
    Assert.EndsWith(Marker, datagram, StringComparison.Ordinal);
    Assert.DoesNotContain("<", datagram, StringComparison.Ordinal);
  }

  /// <summary>The property keeps the configured object, and a later set takes effect.</summary>
  [Fact]
  public void TheConfiguredEncodingIsKeptAndCanChange()
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1 };

    Assert.Same(latin1, appender.Encoding);
    appender.Encoding = Encoding.UTF8;
    Assert.Equal(Encoding.UTF8.GetBytes("\u00e4"), GetDatagramBytes(appender, "\u00e4"));
  }

  /// <summary>A null encoding fails where it is set, not on the first event.</summary>
  [Fact]
  public void ANullEncodingIsRejected()
    => Assert.Throws<ArgumentNullException>(() => new UdpAppender().Encoding = null!);

  /// <summary>The maximum UDP payload of an IPv4 packet, measured as the first size the socket rejects minus one.</summary>
  [Fact]
  public void MaxDatagramSizeDefaultsTo65507()
    => Assert.Equal(65507, new UdpAppender().MaxDatagramSize);

  /// <summary>Below 512 nothing useful fits, above 65507 an IPv4 socket rejects the datagram.</summary>
  [Theory]
  [InlineData(511)]
  [InlineData(65508)]
  public void MaxDatagramSizeRejectsValuesOutsideTheRange(int value)
    => Assert.Throws<ArgumentOutOfRangeException>(() => new UdpAppender().MaxDatagramSize = value);

  /// <summary>An event that fits is sent exactly as the layout rendered it.</summary>
  [Fact]
  public void AMessageThatFitsIsEncodedUnchanged()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8 };

    Assert.Equal(Encoding.UTF8.GetBytes("hello"), GetDatagramBytes(appender, "hello"));
  }

  /// <summary>An event of exactly the limit still fits, so nothing is cut and nothing reported.</summary>
  [Fact]
  public void AMessageOfExactlyTheLimitIsEncodedUnchanged()
  {
    UdpAppender appender = new() { Encoding = Encoding.ASCII, MaxDatagramSize = 512 };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    byte[] datagram = GetDatagramBytes(appender, new string('a', 512));

    Assert.Equal(Encoding.ASCII.GetBytes(new string('a', 512)), datagram);
    Assert.Empty(errorHandler.Messages);
  }

  /// <summary>
  /// An oversize datagram used to be rejected by the socket, which cost the whole event.
  /// </summary>
  [Fact]
  public void AnOversizeMessageIsTruncatedInsteadOfLost()
  {
    UdpAppender appender = new() { Encoding = Encoding.ASCII, MaxDatagramSize = 512 };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    byte[] datagram = GetDatagramBytes(appender, new string('a', 1000));

    Assert.Equal(512, datagram.Length);
    Assert.EndsWith(Marker, Encoding.ASCII.GetString(datagram), StringComparison.Ordinal);
    Assert.Single(errorHandler.Messages);
  }

  /// <summary>A cut inside a character would encode as the replacement character.</summary>
  [Fact]
  public void TruncationDoesNotSplitAMultiByteCharacter()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 513 };
    appender.ErrorHandler = new RecordingErrorHandler();

    string decoded = Encoding.UTF8.GetString(GetDatagramBytes(appender, new string('\u00e4', 1000)));

    // 513 bytes hold the 14 byte marker and 249 of the two byte characters.
    Assert.Equal(new string('\u00e4', 249) + Marker, decoded);
  }

  /// <summary>The same for a cut between the two halves of a surrogate pair.</summary>
  [Fact]
  public void TruncationDoesNotSplitASurrogatePair()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 515 };
    appender.ErrorHandler = new RecordingErrorHandler();

    string decoded = Encoding.UTF8.GetString(GetDatagramBytes(appender, string.Concat(Enumerable.Repeat("\U0001f600", 1000))));

    Assert.EndsWith(Marker, decoded, StringComparison.Ordinal);
    Assert.DoesNotContain("\ufffd", decoded, StringComparison.Ordinal);
  }

  /// <summary>
  /// A cut inside a CDATA section left it open. In a file of appended datagrams the end of a later
  /// section closed it, and the events between read as text without any parser error.
  /// </summary>
  [Fact]
  public void ACutXmlEventDoesNotSwallowTheEventsAfterIt()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 1024 };
    appender.ErrorHandler = new RecordingErrorHandler();
    XmlLayout layout = new();
    string collected = Encoding.UTF8.GetString(GetDatagramBytes(appender, Render(layout, "<<<<<" + new string('a', 3000))))
      + Render(layout, "bob") + Render(layout, "<<<<<carol");

    XmlDocument document = new();
    Assert.Throws<XmlException>(() => document.LoadXml($"<log xmlns:log4net=\"log4net\">{collected}</log>"));
  }

  private static string Render(XmlLayout layout, string message)
    => layout.Format(new LoggingEvent(new() { Level = Level.Warn, LoggerName = "Login", Message = message }));
}
