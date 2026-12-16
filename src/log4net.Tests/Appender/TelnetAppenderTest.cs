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

#if LOG4NET_NET35
extern alias bridge;
#endif

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
#if LOG4NET_NET35
using bridge::System.Threading.Tasks;
#else
using System.Threading.Tasks;
#endif
using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender.Internal;
using log4net.Util;
using Xunit;
using ILogger = log4net.Core.ILogger;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="TelnetAppender"/>
/// </summary>
public sealed class TelnetAppenderTest(ITestOutputHelper output)
{
  /// <summary>
  /// Simple Test for the <see cref="TelnetAppender"/>
  /// </summary>
  /// <remarks>
  /// https://github.com/apache/logging-log4net/issues/194
  /// https://stackoverflow.com/questions/79053363/log4net-telnetappender-doesnt-work-after-migrate-to-log4net-3
  /// </remarks>
  /// <summary>
  /// An unpaired surrogate used to throw while encoding, and Send reads any throw as a client
  /// that hung up, so one such event reached nobody and disconnected everybody.
  /// </summary>
  [Fact]
  public void ContentThatCannotBeEncodedDoesNotDisconnectTheClient()
    => Assert.Contains(@"poison\ud800event", ReceiveLogged("poison\ud800event"), StringComparison.Ordinal);

  /// <summary>
  /// A NUL is sent as <c>\0</c>, since a Telnet client drops it.
  /// </summary>
  [Fact]
  public void ANulIsSentEscaped()
  {
    string received = ReceiveLogged("adm\0in");

    Assert.Contains(@"adm\0in", received, StringComparison.Ordinal);
    // Ordinal, since Does.Not.Contain finds a NUL that is not there.
    Assert.True(received.IndexOf("\0", StringComparison.Ordinal) < 0);
  }

  /// <summary>
  /// Logs <paramref name="content"/> and then a marker to a connected client, and returns what it received.
  /// </summary>
  /// <remarks>The marker only arrives if the client survived the content.</remarks>
  private string ReceiveLogged(string content)
  {
    StringBuilder received = new();
    object receivedSyncRoot = new();

    int port = FindFreeTcpPort();
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      $"""
      <log4net>
        <appender name="TelnetAppender" type="log4net.Appender.TelnetAppender">
          <port value="{port}" />
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%message%newline" />
          </layout>
        </appender>
        <root>
          <level value="INFO"/>
          <appender-ref ref="TelnetAppender"/>
        </root>
      </log4net>
      """);
    string marker = Guid.NewGuid().ToString();
    ILoggerRepository repository = LogManager.CreateRepository(marker);
    XmlConfigurator.Configure(repository, log4NetConfig["log4net"]!);
    try
    {
      using (SimpleTelnetClient telnetClient = new(Received, port))
      {
        telnetClient.Run(output.WriteLine);
        WaitFor("welcome message", WelcomeMessage);

        ILogger logger = repository.GetLogger("Telnet");
        logger.Log(typeof(TelnetAppenderTest), Level.Info, content, null);
        logger.Log(typeof(TelnetAppenderTest), Level.Info, marker, null);
        WaitFor("the marker after the content", marker);
      }
    }
    finally
    {
      repository.Shutdown();
    }

    return ReceivedText();

    void Received(string message)
    {
      lock (receivedSyncRoot)
      {
        received.Append(message);
      }
    }

    string ReceivedText()
    {
      lock (receivedSyncRoot)
      {
        return received.ToString();
      }
    }

    void WaitFor(string what, string expected)
    {
      Stopwatch stopwatch = Stopwatch.StartNew();
      while (ReceivedText().IndexOf(expected, StringComparison.Ordinal) < 0)
      {
        if (stopwatch.Elapsed > _receiveTimeout)
        {
          Assert.Fail($"Timeout waiting for {what} - received so far: '{ReceivedText()}'");
        }
        Thread.Sleep(20);
      }
    }
  }

  /// <summary>
  /// Maximum time to wait for a message to arrive at the client.
  /// </summary>
  private static readonly TimeSpan _receiveTimeout = TimeSpan.FromSeconds(30);

  private const string WelcomeMessage = "TelnetAppender";

  private const string TooManyConnectionsMessage = "Sorry - Too many connections.";

  [Fact]
  public void TelnetTest()
  {
    // The received data is a TCP byte stream - the server writes are not necessarily
    // mapped 1:1 to the client reads, so the test asserts on the accumulated text
    // instead of counting the individual reads.
    StringBuilder received = new();
    object receivedSyncRoot = new();

    XmlDocument log4NetConfig = new();
    int port = FindFreeTcpPort();
    log4NetConfig.LoadXml(
      $"""
      <log4net>
        <appender name="TelnetAppender" type="log4net.Appender.TelnetAppender">
          <port value="{port}" />
          <layout type="log4net.Layout.PatternLayout">
            <conversionPattern value="%date %-5level - %message%newline" />
          </layout>
        </appender>
        <root>
          <level value="INFO"/>
          <appender-ref ref="TelnetAppender"/>
        </root>
      </log4net>
      """);
    string logId = Guid.NewGuid().ToString();
    ILoggerRepository repository = LogManager.CreateRepository(logId);
    XmlConfigurator.Configure(repository, log4NetConfig["log4net"]!);
    try
    {
      using (SimpleTelnetClient telnetClient = new(Received, port))
      {
        telnetClient.Run(output.WriteLine);
        WaitForReceived("welcome message", WelcomeMessage);
        ILogger logger = repository.GetLogger("Telnet");
        logger.Log(typeof(TelnetAppenderTest), Level.Info, logId, null);
        WaitForReceived("log message", logId);
      }
    }
    finally
    {
      repository.Shutdown();
    }
    string allReceived = ReceivedText();
    Assert.StartsWith(WelcomeMessage, allReceived, StringComparison.Ordinal);
    Assert.Contains(logId, allReceived, StringComparison.Ordinal);

    void Received(string message)
    {
      lock (receivedSyncRoot)
      {
        received.Append(message);
      }
    }

    string ReceivedText()
    {
      lock (receivedSyncRoot)
      {
        return received.ToString();
      }
    }

    void WaitForReceived(string what, string expected)
    {
      Stopwatch stopwatch = Stopwatch.StartNew();
      while (ReceivedText().IndexOf(expected, StringComparison.Ordinal) < 0)
      {
        if (stopwatch.Elapsed > _receiveTimeout)
        {
          Assert.Fail($"Timeout waiting for {what} - received so far: '{ReceivedText()}'");
        }
        Thread.Sleep(20);
      }
    }
  }

  /// <summary>
  /// Writes to a client block while the appender lock is held, so the send timeout has to be
  /// finite by default - otherwise a client that stops reading suspends all logging.
  /// </summary>
  [Fact]
  public void SendTimeoutMillisDefaultsToAFiniteValue()
    => Assert.Equal(5000, new TelnetAppender().SendTimeoutMillis);

  /// <summary>
  /// 0 is the documented opt-out that restores blocking indefinitely; a negative timeout has no
  /// meaning for <see cref="Socket.SendTimeout"/> and is rejected instead of being silently
  /// reinterpreted.
  /// </summary>
  [Fact]
  public void SendTimeoutMillisRejectsNegativeValuesButAllowsZero()
  {
    TelnetAppender appender = new();

    Assert.Throws<ArgumentOutOfRangeException>(() => appender.SendTimeoutMillis = -1);

    appender.SendTimeoutMillis = 0;
    Assert.Equal(0, appender.SendTimeoutMillis);

    appender.SendTimeoutMillis = 250;
    Assert.Equal(250, appender.SendTimeoutMillis);
  }

  /// <summary>
  /// The stream is unauthenticated, so an appender nobody configured an address for must not be
  /// reachable from another machine.
  /// </summary>
  [Fact]
  public void ListenAddressDefaultsToLoopback()
    => Assert.Equal(IPAddress.Loopback, new TelnetAppender().ListenAddress);

  /// <summary>
  /// Remote monitoring is still available, it just has to be asked for.
  /// </summary>
  [Theory]
  [InlineData("::")] // EveryIPv6InterfaceCanBeAskedFor
  [InlineData("0.0.0.0")] // EveryIPv4InterfaceCanBeAskedFor
  public void EveryInterfaceCanBeAskedFor(string address)
    => Assert.Equal(IPAddress.Parse(address),
      new TelnetAppender { ListenAddress = IPAddress.Parse(address) }.ListenAddress);

  /// <summary>
  /// Clients are written to from a background thread, so the queue has to be bounded and the wait
  /// for room short: a full queue costs one such wait until a send succeeds.
  /// </summary>
  [Fact]
  public void SendQueueDefaults()
  {
    TelnetAppender appender = new();

    Assert.Equal(500, appender.SendQueueSize);
    Assert.Equal(50, appender.EnqueueTimeoutMillis);
  }

  /// <summary>
  /// A queue of no size cannot hold anything, and a negative wait has no meaning.
  /// </summary>
  [Fact]
  public void SendQueueSettingsRejectMeaninglessValues()
  {
    TelnetAppender appender = new();

    Assert.Throws<ArgumentOutOfRangeException>(() => appender.SendQueueSize = 0);
    Assert.Throws<ArgumentOutOfRangeException>(() => appender.EnqueueTimeoutMillis = -1);

    appender.EnqueueTimeoutMillis = 0;
    Assert.Equal(0, appender.EnqueueTimeoutMillis);
  }

  /// <summary>
  /// A client that connects and then stops reading fills its receive window, and writing to it
  /// used to block the logging thread for the whole send timeout, once per client. Logging must
  /// now return promptly however badly the client behaves.
  /// </summary>
  [Fact]
  public void SlowReadersDoNotDelayLogging()
  {
    const int deadReaderCount = 4;
    const int sendTimeoutMillis = 2_000;
    // A loopback write blocks once roughly 1 MB is outstanding against the client's 1 KB receive
    // buffer, measured, so send comfortably past that.
    const int eventCount = 400;

    int port = FindFreeTcpPort();
    TelnetAppender appender = new()
    {
      Port = port,
      ListenAddress = IPAddress.Loopback,
      Layout = new PatternLayout("%message%newline"),
      SendTimeoutMillis = sendTimeoutMillis
    };
    appender.ActivateOptions();

    List<SimpleTelnetClient> deadReaders = [];
    try
    {
      for (int i = 0; i < deadReaderCount; i++)
      {
        SimpleTelnetClient deadReader = new(_ => { }, port);
        deadReaders.Add(deadReader);
        deadReader.ConnectAndStopReading();
      }

      string message = new('x', 4_096);
      Stopwatch stopwatch = Stopwatch.StartNew();
      LogLog.ExecuteWithoutEmittingInternalMessages(() =>
      {
        for (int i = 0; i < eventCount; i++)
        {
          appender.DoAppend(CreateEvent(message));
        }
      });
      stopwatch.Stop();

      // Writing synchronously costs SendTimeoutMillis per stalled client before it is evicted,
      // serially and under the appender lock: 8s here, and 100s with the 20-client cap and the
      // default timeout. Queueing costs the enqueue wait at worst.
      Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(deadReaderCount * sendTimeoutMillis / 2), "logging blocked behind clients that stopped reading");
    }
    finally
    {
      // Let the pump finish before Close waits for a drain.
      foreach (SimpleTelnetClient deadReader in deadReaders)
      {
        deadReader.Dispose();
      }
      LogLog.ExecuteWithoutEmittingInternalMessages(appender.Close);
    }
  }

  /// <summary>
  /// A queue that cannot keep up drops, rather than growing or making the logging thread wait.
  /// The loss costs the telnet stream only, so it is counted and reported once instead of per
  /// event, which would be a denial of service of its own.
  /// </summary>
  [Fact]
  public void AFullQueueDropsAndReportsOnce()
  {
    int port = FindFreeTcpPort();
    RecordingErrorHandler errorHandler = new();
    TelnetAppender appender = new()
    {
      Port = port,
      ListenAddress = IPAddress.Loopback,
      Layout = new PatternLayout("%message%newline"),
      // A queue this small fills as soon as the client stops reading, and nothing waits for room.
      SendQueueSize = 4,
      EnqueueTimeoutMillis = 0,
      // Only bounds Close, where the sender is still stuck on this client.
      SendTimeoutMillis = 1_000,
      ErrorHandler = errorHandler
    };
    appender.ActivateOptions();

    using SimpleTelnetClient deadReader = new(_ => { }, port);
    try
    {
      deadReader.ConnectAndStopReading();

      // More than the socket buffers hold, so the sender blocks whatever its speed.
      for (int i = 0; i < 200; i++)
      {
        appender.DoAppend(CreateEvent(new string('x', 65_536)));
      }

      // the drop must be reported exactly once, however many events are lost
      Assert.Single(errorHandler.Messages.FindAll(m => m.IndexOf("was dropped", StringComparison.Ordinal) >= 0));
    }
    finally
    {
      appender.Close();
    }
  }

  private static LoggingEvent CreateEvent(string message)
    => new(new LoggingEventData { Level = Level.Info, Message = message, LoggerName = "TelnetTest" });

  /// <summary>
  /// Binding to the loopback address has to keep the port unreachable from other machines, which
  /// is what an operator asking for it wants. A peer other than the appender counts as unreachable.
  /// </summary>
  [Fact]
  public void ListenAddressBindsOnlyThatAddress()
  {
    int port = FindFreeTcpPort();
    TelnetAppender appender = new()
    {
      Port = port,
      ListenAddress = IPAddress.Loopback,
      Layout = new PatternLayout("%message%newline")
    };
    appender.ActivateOptions();
    try
    {
      // The loopback listener accepts a loopback connection.
      using (Socket loopback = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
      {
        loopback.Connect(new IPEndPoint(IPAddress.Loopback, port));
        Assert.True(loopback.Connected);
      }

      // and nothing is listening on the machine's other addresses
      IPAddress? routable = Array.Find(
        Dns.GetHostAddresses(Dns.GetHostName()),
        address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));
      Assert.SkipWhen(routable is null, "no non-loopback IPv4 address on this machine to test against");

      using Socket external = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
      string greeting = ReadGreeting(external, new IPEndPoint(routable!, port));
      if (greeting.StartsWith(WelcomeMessage, StringComparison.Ordinal)
        || greeting.StartsWith(TooManyConnectionsMessage, StringComparison.Ordinal))
      {
        Assert.Fail(DescribeUnexpectedConnection(external, port, greeting));
      }
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>
  /// A write can fail for a reason that is not a dead client, which once cost every client at once.
  /// </summary>
  [Fact]
  public void AnUnexpectedSendFailureKeepsTheClientConnected()
  {
    int port = FindFreeTcpPort();
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    using IDisposable handler = handlerType.Construct<IDisposable>([IPAddress.Loopback, port, 0]);

    using TcpClient first = new();
    using TcpClient second = new();
    first.Connect(IPAddress.Loopback, port);
    second.Connect(IPAddress.Loopback, port);
    WaitForClients(2);

    // Only the first client fails, so the second one shows the loop ran to the end.
    object firstClient = Clients()[0]!;
    using UnflushableStream poison = new();
    using StreamWriter poisonedWriter = new(poison);
    firstClient.SetFieldValue("_writer", poisonedWriter);

    const string payload = "the second client must still get this";
    try
    {
      Assert.IsType<NotSupportedException>(Assert.ThrowsAny<Exception>(() => handler.Invoke("Send", [payload])).InnerException);
      // the failing client stopped the send
      Assert.Contains(payload, ReadFrom(second), StringComparison.Ordinal);
      // a client was dropped over our own bug
      Assert.Equal(2, Clients().Count);
    }
    finally
    {
      // Or disposing the writer below throws and hides whichever assertion failed.
      poison.FailOnFlush = false;
    }

    IList Clients() => handler.GetFieldValue<IList>("_clients");

    string ReadFrom(TcpClient client)
    {
      StringBuilder text = new();
      client.ReceiveTimeout = (int)_receiveTimeout.TotalMilliseconds;
      byte[] buffer = new byte[512];
      Stopwatch stopwatch = Stopwatch.StartNew();
      while (text.ToString().IndexOf(payload, StringComparison.Ordinal) < 0 && stopwatch.Elapsed < _receiveTimeout)
      {
        int read;
        try
        {
          read = client.GetStream().Read(buffer, 0, buffer.Length);
        }
        catch (IOException)
        {
          // Nothing arrived, so return what did and let the assertion say what was missing.
          break;
        }

        if (read == 0)
        {
          // The peer closed, so no more is coming.
          break;
        }

        text.Append(Encoding.UTF8.GetString(buffer, 0, read));
      }
      return text.ToString();
    }

    void WaitForClients(int expected)
    {
      Stopwatch stopwatch = Stopwatch.StartNew();
      while (Clients().Count < expected && stopwatch.Elapsed < _receiveTimeout)
      {
        Thread.Sleep(10);
      }
      // the clients did not connect
      Assert.Equal(expected, Clients().Count);
    }
  }

  /// <summary>A stream that takes writes and refuses to flush them while armed.</summary>
  private sealed class UnflushableStream : MemoryStream
  {
    /// <summary>Whether a flush fails. Disarm before disposing the writer that holds it.</summary>
    internal bool FailOnFlush { get; set; } = true;

    /// <inheritdoc/>
    public override void Flush()
    {
      if (FailOnFlush)
      {
        throw new NotSupportedException();
      }
    }
  }

  /// <summary>
  /// Connects and returns the first line the peer sends, empty if it refuses, closes or stays silent.
  /// </summary>
  private static string ReadGreeting(Socket socket, IPEndPoint endPoint)
  {
    StringBuilder text = new();
    try
    {
      socket.Connect(endPoint);
      // Generous, since a slow accept must not pass as silence. Only a silent proxy pays for it.
      socket.ReceiveTimeout = (int)_receiveTimeout.TotalMilliseconds;
      byte[] buffer = new byte[256];
      int read;
      do
      {
        read = socket.Receive(buffer);
        text.Append(Encoding.ASCII.GetString(buffer, 0, read));
      }
      while (read > 0 && Array.IndexOf(buffer, (byte)'\n', 0, read) < 0);
    }
    catch (SocketException)
    {
      // Refused, or silent until the timeout: either way the appender did not answer.
    }
    return text.ToString();
  }

  /// <summary>
  /// Collects what a reviewer needs to tell who accepted a connection that should have been refused.
  /// </summary>
  private static string DescribeUnexpectedConnection(Socket connected, int port, string greeting)
  {
    StringBuilder text = new();
    text.AppendLine($"peer sent: {greeting.Trim()}");
    // A failing lookup must not hide the assertion this message belongs to.
    try
    {
      text.AppendLine($"connected from {connected.LocalEndPoint} to {connected.RemoteEndPoint}");
      text.AppendLine($"host name {Dns.GetHostName()} resolves to [{string.Join(", ", (object[])Dns.GetHostAddresses(Dns.GetHostName()))}]");
      foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
      {
        string[] addresses = Array.ConvertAll([.. nic.GetIPProperties().UnicastAddresses], a => a.Address.ToString());
        text.AppendLine($"interface {nic.Name} ({nic.NetworkInterfaceType}, {nic.OperationalStatus}): {string.Join(", ", addresses)}");
      }
      IPEndPoint[] listeners = Array.FindAll(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(), l => l.Port == port);
      text.AppendLine($"listeners on port {port}: [{string.Join(", ", (object[])listeners)}]");
    }
    catch (Exception e) when (!e.IsFatal())
    {
      text.AppendLine($"diagnostics failed: {e.Message}");
    }
    return text.ToString();
  }

  /// <summary>
  /// A connection already waiting when the appender accepts again must not be handled inside the
  /// callback of the one before it, or clients that keep the backlog filled nest callbacks until the
  /// stack overflows.
  /// </summary>
  [Fact]
  public void AcceptCallbacksDoNotNest()
  {
    const int connections = 50;
    int port = FindFreeTcpPort();
    List<TcpClient> peers = [];
    int deepest = 0;
    using ManualResetEventSlim allAccepted = new();

    // The handler reports each accepted connection from inside the accept callback, so the next
    // peer connects while that callback runs and is waiting when the handler accepts again.
    void InsideOnConnect(object? source, LogReceivedEventArgs e)
    {
      if (!e.LogLog.Message.StartsWith("Accepting connection from", StringComparison.Ordinal))
      {
        return;
      }

      int depth = 0;
      foreach (StackFrame frame in new StackTrace().GetFrames())
      {
        if (frame.GetMethod()?.Name == "OnConnect")
        {
          depth++;
        }
      }

      deepest = Math.Max(deepest, depth);
      if (peers.Count < connections)
      {
        peers.Add(new TcpClient(IPAddress.Loopback.ToString(), port));
      }
      else
      {
        allAccepted.Set();
      }
    }

    bool internalDebugging = LogLog.InternalDebugging;
    LogLog.InternalDebugging = true;
    LogLog.LogReceived += InsideOnConnect;
    TelnetAppender appender = new() { Port = port, Layout = new PatternLayout("%message%newline") };
    // The handler has to act inside the event, so it stays; the console stays quiet.
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      try
      {
        appender.ActivateOptions();
        peers.Add(new TcpClient(IPAddress.Loopback.ToString(), port));
        Assert.True(allAccepted.Wait(_receiveTimeout), "not all connections were accepted");
      }
      finally
      {
        LogLog.LogReceived -= InsideOnConnect;
        LogLog.InternalDebugging = internalDebugging;
        appender.Close();
        peers.ForEach(peer => peer.Dispose());
      }
    });

    Assert.Equal(1, deepest);
  }

  /// <summary>
  /// A connection accepted after <c>Dispose</c> has swept the clients is closed, not registered.
  /// </summary>
  [Fact]
  public void AConnectionAcceptedAfterDisposeIsClosed()
  {
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    IDisposable handler = handlerType.Construct<IDisposable>([IPAddress.Loopback, FindFreeTcpPort(), 0]);
    handler.Dispose();
    using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    listener.Listen(1);
    using TcpClient peer = new(IPAddress.Loopback.ToString(), ((IPEndPoint)listener.LocalEndPoint!).Port);
    using Socket accepted = listener.Accept();

    TaskCompletionSource<Socket> acceptTask = new();
    acceptTask.SetResult(accepted);
    handler.Invoke("OnConnect", [acceptTask.Task]);

    Assert.Throws<ObjectDisposedException>(() => accepted.Available);
    Assert.Empty(handler.GetFieldValue<IList>("_clients"));
  }

  /// <summary>A client registered after <c>Dispose</c> swept the list is closed instead.</summary>
  [Fact]
  public void AClientAddedAfterDisposeIsClosed()
  {
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    IDisposable handler = handlerType.Construct<IDisposable>([IPAddress.Loopback, FindFreeTcpPort(), 0]);
    handler.Dispose();
    using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    listener.Listen(1);
    using TcpClient peer = new(IPAddress.Loopback.ToString(), ((IPEndPoint)listener.LocalEndPoint!).Port);
    using Socket accepted = listener.Accept();
    using IDisposable client = handlerType.NonPublicNestedType("SocketClient").Construct<IDisposable>([accepted]);

    handler.Invoke("AddClient", [client]);

    Assert.Throws<ObjectDisposedException>(() => accepted.Available);
    Assert.Empty(handler.GetFieldValue<IList>("_clients"));
  }

  /// <summary>An accept that cannot start on a live handler is reported, not swallowed.</summary>
  [Fact]
  public void AnAcceptThatCannotStartIsReported()
  {
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    using IDisposable handler = handlerType.Construct<IDisposable>([IPAddress.Loopback, FindFreeTcpPort(), 0]);
    handler.GetFieldValue<Socket>("_serverSocket").Dispose();
    List<LogLog> messages = [];

    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      handler.Invoke("AcceptConnection", []);
    });

    Assert.Contains("Failed to accept further connections.", messages.ConvertAll(message => message.Message));
  }

  /// <summary>
  /// Asks the OS for a currently unused TCP port - a fixed port would collide with
  /// other tests or processes on the build machine.
  /// </summary>
  private static int FindFreeTcpPort()
  {
    using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    socket.Bind(new IPEndPoint(IPAddress.Any, 0));
    if (socket.LocalEndPoint is IPEndPoint endPoint)
    {
      return endPoint.Port;
    }
    throw new InvalidOperationException("Could not determine a free TCP port");
  }
}