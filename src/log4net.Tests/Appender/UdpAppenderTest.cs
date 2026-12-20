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
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Xml;
using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="UdpAppender"/>
/// </summary>
[TestFixture]
public sealed class UdpAppenderTest
{
  private const string Marker = "...[truncated]";

  /// <summary>Calls the internal encoder the way <c>Append</c> does.</summary>
  private static byte[] GetDatagramBytes(UdpAppender appender, string message)
    => appender.Invoke<byte[]>(nameof(GetDatagramBytes), [message]);

  /// <summary>A character the encoding cannot carry is escaped, not replaced by a best fit.</summary>
  [Test]
  public void UnencodableCharactersAreEscaped()
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1 };

    Assert.That(latin1.GetString(GetDatagramBytes(appender, "a\uff1cb\u00e4\U0001f600")),
      Is.EqualTo("a\\uff1cb\u00e4\\ud83d\\ude00"));
  }

  /// <summary>The escapes count towards the limit. At 513 .NET cuts into one, net462 stops before it.</summary>
  [TestCase(512)]
  [TestCase(513)]
  public void TruncationCountsTheEscapes(int maxDatagramSize)
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1, MaxDatagramSize = maxDatagramSize };
    appender.ErrorHandler = new RecordingErrorHandler();

    string datagram = latin1.GetString(GetDatagramBytes(appender, new string('\uff1c', 1000)));

    Assert.That(datagram.Length, Is.InRange(512, maxDatagramSize));
    Assert.That(datagram, Does.StartWith(@"\uff1c\uff1c").And.EndWith(Marker));
    Assert.That(datagram, !Contains.Substring("<").Using(StringComparison.Ordinal));
  }

  /// <summary>The property keeps the configured object, and a later set takes effect.</summary>
  [Test]
  public void TheConfiguredEncodingIsKeptAndCanChange()
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    UdpAppender appender = new() { Encoding = latin1 };

    Assert.That(appender.Encoding, Is.SameAs(latin1));
    appender.Encoding = Encoding.UTF8;
    Assert.That(GetDatagramBytes(appender, "\u00e4"), Is.EqualTo(Encoding.UTF8.GetBytes("\u00e4")));
  }

  /// <summary>A null encoding fails where it is set, not on the first event.</summary>
  [Test]
  public void ANullEncodingIsRejected()
    => Assert.That(() => new UdpAppender().Encoding = null!, Throws.ArgumentNullException);

  /// <summary>The maximum UDP payload of an IPv4 packet, measured as the first size the socket rejects minus one.</summary>
  [Test]
  public void MaxDatagramSizeDefaultsTo65507()
    => Assert.That(new UdpAppender().MaxDatagramSize, Is.EqualTo(65507));

  /// <summary>Below 512 nothing useful fits, above 65507 an IPv4 socket rejects the datagram.</summary>
  [TestCase(511)]
  [TestCase(65508)]
  public void MaxDatagramSizeRejectsValuesOutsideTheRange(int value)
    => Assert.That(() => new UdpAppender().MaxDatagramSize = value,
      Throws.TypeOf<ArgumentOutOfRangeException>());

  /// <summary>An event that fits is sent exactly as the layout rendered it.</summary>
  [Test]
  public void AMessageThatFitsIsEncodedUnchanged()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8 };

    Assert.That(GetDatagramBytes(appender, "hello"), Is.EqualTo(Encoding.UTF8.GetBytes("hello")));
  }

  /// <summary>An event of exactly the limit still fits, so nothing is cut and nothing reported.</summary>
  [Test]
  public void AMessageOfExactlyTheLimitIsEncodedUnchanged()
  {
    UdpAppender appender = new() { Encoding = Encoding.ASCII, MaxDatagramSize = 512 };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    byte[] datagram = GetDatagramBytes(appender, new string('a', 512));

    Assert.That(datagram, Is.EqualTo(Encoding.ASCII.GetBytes(new string('a', 512))));
    Assert.That(errorHandler.Messages, Is.Empty);
  }

  /// <summary>
  /// An oversize datagram used to be rejected by the socket, which cost the whole event.
  /// </summary>
  [Test]
  public void AnOversizeMessageIsTruncatedInsteadOfLost()
  {
    UdpAppender appender = new() { Encoding = Encoding.ASCII, MaxDatagramSize = 512 };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    byte[] datagram = GetDatagramBytes(appender, new string('a', 1000));

    Assert.That(datagram, Has.Length.EqualTo(512));
    Assert.That(Encoding.ASCII.GetString(datagram), Does.EndWith(Marker));
    Assert.That(errorHandler.Messages, Has.Count.EqualTo(1));
  }

  /// <summary>A cut inside a character would encode as the replacement character.</summary>
  [Test]
  public void TruncationDoesNotSplitAMultiByteCharacter()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 513 };
    appender.ErrorHandler = new RecordingErrorHandler();

    string decoded = Encoding.UTF8.GetString(GetDatagramBytes(appender, new string('\u00e4', 1000)));

    // 513 bytes hold the 14 byte marker and 249 of the two byte characters.
    Assert.That(decoded, Is.EqualTo(new string('\u00e4', 249) + Marker));
  }

  /// <summary>The same for a cut between the two halves of a surrogate pair.</summary>
  [Test]
  public void TruncationDoesNotSplitASurrogatePair()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 515 };
    appender.ErrorHandler = new RecordingErrorHandler();

    string decoded = Encoding.UTF8.GetString(GetDatagramBytes(appender, string.Concat(Enumerable.Repeat("\U0001f600", 1000))));

    Assert.That(decoded, Does.EndWith(Marker));
    Assert.That(decoded, !Contains.Substring("\ufffd").Using(StringComparison.Ordinal));
  }

  /// <summary>
  /// A cut inside a CDATA section left it open. In a file of appended datagrams the end of a later
  /// section closed it, and the events between read as text without any parser error.
  /// </summary>
  [Test]
  public void ACutXmlEventDoesNotSwallowTheEventsAfterIt()
  {
    UdpAppender appender = new() { Encoding = Encoding.UTF8, MaxDatagramSize = 1024 };
    appender.ErrorHandler = new RecordingErrorHandler();
    XmlLayout layout = new();
    string collected = Encoding.UTF8.GetString(GetDatagramBytes(appender, Render(layout, "<<<<<" + new string('a', 3000))))
      + Render(layout, "bob") + Render(layout, "<<<<<carol");

    XmlDocument document = new();
    Assert.That(() => document.LoadXml($"<log xmlns:log4net=\"log4net\">{collected}</log>"), Throws.TypeOf<XmlException>());
  }

  /// <summary>
  /// The client of the first activation kept <c>LocalPort</c>, so the second could not bind it and
  /// the appender sent nothing more.
  /// </summary>
  [Test]
  public void ASecondActivationKeepsSendingFromLocalPort()
  {
    using UdpClient collector = new(new IPEndPoint(IPAddress.Loopback, 0));
    collector.Client.ReceiveTimeout = 30_000;
    RecordingErrorHandler errorHandler = new();
    ExposedClientAppender appender = new()
    {
      LocalPort = FreeUdpPort(),
      RemoteAddress = IPAddress.Loopback,
      RemotePort = ((IPEndPoint)collector.Client.LocalEndPoint!).Port,
      Encoding = Encoding.UTF8,
      Layout = new PatternLayout("%message"),
      ErrorHandler = errorHandler
    };
    appender.ActivateOptions();
    try
    {
      appender.ActivateOptions();
      appender.DoAppend(new LoggingEvent(new() { Level = Level.Info, Message = "second", LoggerName = "Udp" }));

      Assert.That(errorHandler.Messages, Is.Empty);
      IPEndPoint? sender = null;
      Assert.That(Encoding.UTF8.GetString(collector.Receive(ref sender)), Is.EqualTo("second"));
      Assert.That(sender?.Port, Is.EqualTo(appender.LocalPort));
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>Without a <c>LocalPort</c> nothing failed, but each activation left a socket open.</summary>
  [Test]
  public void ASecondActivationClosesTheFirstClient()
  {
    ExposedClientAppender appender = new() { RemoteAddress = IPAddress.Loopback, Layout = new PatternLayout("%message") };
    appender.ActivateOptions();
    try
    {
      Socket first = appender.CurrentClient!.Client;

      appender.ActivateOptions();

      Assert.That(() => first.Available, Throws.TypeOf<ObjectDisposedException>());
      Assert.That(appender.CurrentClient, Is.Not.Null);
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>A logging call takes the same lock, so it never meets a closed client.</summary>
  [Test]
  public void TheClientIsReplacedUnderTheAppenderLock()
  {
    ExposedClientAppender appender = new() { RemoteAddress = IPAddress.Loopback, Layout = new PatternLayout("%message") };

    appender.ActivateOptions();
    appender.Close();

    Assert.That(appender.WasLockHeld, Is.True);
  }

  /// <summary>The old client closes under the same lock: a logging call never sends through a closed client.</summary>
  [Test]
  public void TheOldClientIsClosedUnderTheAppenderLock()
  {
    ExposedClientAppender appender = new() { RemoteAddress = IPAddress.Loopback, Layout = new PatternLayout("%message") };
    LockRecordingClient old = appender.UseLockRecordingClient();

    appender.ActivateOptions();
    appender.Close();

    Assert.That(old.WasLockHeldOnClose, Is.True);
  }

  /// <summary>Nothing could close a socket that an activation opens after <c>Close</c>, and it kept <c>LocalPort</c>.</summary>
  [TestCase(typeof(UdpAppender))]
  [TestCase(typeof(RemoteSyslogAppender))]
  public void AnActivationAfterCloseOpensNoSocket(Type appenderType)
  {
    UdpAppender appender = (UdpAppender)Activator.CreateInstance(appenderType)!;
    appender.LocalPort = FreeUdpPort();
    appender.RemoteAddress = IPAddress.Loopback;
    appender.Layout = new PatternLayout("%message");
    appender.ActivateOptions();
    appender.Close();

    appender.ActivateOptions();

    Assert.That(() => new UdpClient(appender.LocalPort).Dispose(), Throws.Nothing);
  }

  /// <summary>A port that was free a moment ago.</summary>
  private static int FreeUdpPort()
  {
    using UdpClient probe = new(new IPEndPoint(IPAddress.Loopback, 0));
    return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
  }

  private static string Render(XmlLayout layout, string message)
    => layout.Format(new LoggingEvent(new() { Level = Level.Warn, LoggerName = "Login", Message = message }));

  private sealed class ExposedClientAppender : UdpAppender
  {
    /// <summary>The client of the latest activation.</summary>
    internal UdpClient? CurrentClient => Client;

    /// <summary>Whether the latest activation created its client under the appender lock.</summary>
    internal bool WasLockHeld { get; private set; }

    /// <inheritdoc/>
    protected override void InitializeClientConnection()
    {
      WasLockHeld = Monitor.IsEntered(LockObj);
      base.InitializeClientConnection();
    }

    /// <summary>Gives the appender a client that notes the lock when it closes, as an earlier activation would have left one.</summary>
    internal LockRecordingClient UseLockRecordingClient()
    {
      LockRecordingClient client = new(LockObj);
      Client = client;
      return client;
    }
  }

  /// <summary>A client that notes whether the closing thread holds a lock.</summary>
  private sealed class LockRecordingClient(object lockObj) : UdpClient
  {
    /// <summary>Whether the thread of the first close held the lock.</summary>
    internal bool? WasLockHeldOnClose { get; private set; }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
      WasLockHeldOnClose ??= Monitor.IsEntered(lockObj);
      base.Dispose(disposing);
    }
  }
}
