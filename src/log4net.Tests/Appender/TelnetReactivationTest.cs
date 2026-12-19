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
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using log4net.Util;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// A second <c>ActivateOptions</c> of <see cref="TelnetAppender"/>, and one that cannot bind its port.
/// </summary>
[TestFixture]
public sealed class TelnetReactivationTest
{
  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

  /// <summary>
  /// The listener of the first activation stayed bound and out of reach of <c>Close</c>.
  /// </summary>
  [Test]
  public void ASecondActivationOnAnotherPortClosesTheFirstListener()
  {
    int firstPort = FreeTcpPort();
    TelnetAppender appender = new() { Port = firstPort, Layout = new PatternLayout("%message%newline") };
    appender.ActivateOptions();
    try
    {
      using Socket viewer = ConnectAndReadWelcome(firstPort);

      // Picked while the first port is bound, so it is another one.
      appender.Port = FreeTcpPort();
      appender.ActivateOptions();

      using Socket second = ConnectAndReadWelcome(appender.Port);
      Assert.That(() => Connect(firstPort), Throws.TypeOf<SocketException>());
      Assert.That(viewer.Receive(new byte[1]), Is.Zero, "the viewer on the first port is still connected");
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>
  /// The first listener held the port, so a second activation without a new port failed to bind.
  /// </summary>
  [Test]
  public void ASecondActivationOnTheSamePortListensAgain()
  {
    int port = FreeTcpPort();
    TelnetAppender appender = new() { Port = port, Layout = new PatternLayout("%message%newline") };
    appender.ActivateOptions();
    try
    {
      using Socket viewer = ConnectAndReadWelcome(port);

      Assert.That(appender.ActivateOptions, Throws.Nothing);

      using Socket second = ConnectAndReadWelcome(port);
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>The sender thread of the first activation ends with it.</summary>
  [Test]
  public void ASecondActivationClosesTheFirstSender()
  {
    TelnetAppender appender = new() { Port = FreeTcpPort(), Layout = new PatternLayout("%message%newline") };
    appender.ActivateOptions();
    try
    {
      BackgroundSender<string> first = appender.GetFieldValue<BackgroundSender<string>>("_sender");

      appender.Port = FreeTcpPort();
      appender.ActivateOptions();

      Assert.That(first.IsFaulted, Is.True, "the sender of the first activation still runs");
      Assert.That(appender.GetFieldValue<BackgroundSender<string>>("_sender").IsFaulted, Is.False);
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary>Events queued before a second activation still go to the clients of the first.</summary>
  [Test]
  public void QueuedEventsReachTheFirstClientsBeforeTheyAreDisconnected()
  {
    int port = FreeTcpPort();
    TelnetAppender appender = new() { Port = port, Layout = new PatternLayout("%message ") };
    appender.ActivateOptions();
    try
    {
      using Socket viewer = ConnectAndReadWelcome(port);
      for (int i = 0; i < 400; i++)
      {
        appender.DoAppend(Event("queued"));
      }
      appender.DoAppend(Event("last"));

      appender.Port = FreeTcpPort();
      appender.ActivateOptions();

      using StreamReader reader = new(new NetworkStream(viewer), Encoding.ASCII);
      Assert.That(reader.ReadToEnd(), Does.EndWith("queued last "));
    }
    finally
    {
      appender.Close();
    }
  }

  /// <summary><c>Close</c> reaches the listener of the last activation.</summary>
  [Test]
  public void CloseStopsTheListenerOfTheSecondActivation()
  {
    TelnetAppender appender = new() { Port = FreeTcpPort(), Layout = new PatternLayout("%message%newline") };
    appender.ActivateOptions();
    appender.ActivateOptions();

    appender.Close();

    Assert.That(() => Connect(appender.Port), Throws.TypeOf<SocketException>());
  }

  /// <summary>Nothing could close a listener that an activation opens after <c>Close</c>.</summary>
  [Test]
  public void AnActivationAfterCloseOpensNoListener()
  {
    TelnetAppender appender = new() { Port = FreeTcpPort(), Layout = new PatternLayout("%message%newline") };
    appender.ActivateOptions();
    appender.Close();

    appender.ActivateOptions();

    Assert.That(() => Connect(appender.Port), Throws.TypeOf<SocketException>());
  }

  /// <summary>
  /// A logging call in flight queues its event before the sender closes, so nothing is reported as dropped.
  /// </summary>
  [Test]
  public void ASecondActivationWaitsForALoggingCallInFlight()
  {
    int port = FreeTcpPort();
    RecordingErrorHandler errorHandler = new();
    using ParkingLayout layout = new();
    TelnetAppender appender = new() { Port = port, Layout = layout, ErrorHandler = errorHandler };
    appender.ActivateOptions();
    try
    {
      using Socket viewer = ConnectAndReadWelcome(port);
      Task logging = Task.Run(() => appender.DoAppend(Event("in flight")));
      Assert.That(layout.Entered.Wait(_timeout), Is.True, "the event was not rendered");

      Task activation = Task.Run(appender.ActivateOptions);
      bool hasOvertaken = activation.Wait(TimeSpan.FromMilliseconds(250));
      layout.Release.Set();

      Assert.That(Task.WaitAll([logging, activation], _timeout), Is.True, "the logging call or the activation did not end");
      Assert.That(hasOvertaken, Is.False, "the activation did not wait for the logging call");
      Assert.That(errorHandler.Messages, Is.Empty);
    }
    finally
    {
      layout.Release.Set();
      appender.Close();
    }
  }

  /// <summary>
  /// A listener that could not bind its port kept its socket open, and no caller could close it.
  /// </summary>
  [Test]
  public void AListenerThatCannotBindClosesItsSocket()
  {
    using Socket occupant = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    occupant.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    occupant.Listen(1);
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    ConstructorInfo constructor = handlerType.GetConstructor([typeof(IPAddress), typeof(int), typeof(int)])!;
    // Constructed in place: an instance whose constructor throws is otherwise out of reach.
#if NET462_OR_GREATER
    object handler = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(handlerType);
#else
    object handler = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(handlerType);
#endif

    Assert.That(() => constructor.Invoke(handler, [IPAddress.Loopback, PortOf(occupant), 0]),
      Throws.InnerException.TypeOf<SocketException>());

    Assert.That(() => handler.GetFieldValue<Socket>("_serverSocket").Available, Throws.TypeOf<ObjectDisposedException>());
  }

  private static LoggingEvent Event(string message)
    => new(new() { Level = Level.Info, Message = message, LoggerName = "Telnet" });

  private static Socket ConnectAndReadWelcome(int port)
  {
    Socket socket = Connect(port);
    byte[] buffer = new byte[256];
    int read = socket.Receive(buffer);
    Assert.That(Encoding.ASCII.GetString(buffer, 0, read), Does.StartWith("TelnetAppender v1.0"));
    return socket;
  }

  private static Socket Connect(int port)
  {
    Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
    {
      ReceiveTimeout = (int)_timeout.TotalMilliseconds
    };
    try
    {
      socket.Connect(new IPEndPoint(IPAddress.Loopback, port));
      return socket;
    }
    catch (SocketException)
    {
      socket.Dispose();
      throw;
    }
  }

  /// <summary>A port that was free a moment ago.</summary>
  private static int FreeTcpPort()
  {
    using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    return PortOf(socket);
  }

  private static int PortOf(Socket socket) => ((IPEndPoint)socket.LocalEndPoint!).Port;

  /// <summary>A layout whose calls wait inside <c>Format</c> until the test lets them go on.</summary>
  private sealed class ParkingLayout : LayoutSkeleton, IDisposable
  {
    /// <summary>Set when a call has reached <c>Format</c>.</summary>
    internal ManualResetEventSlim Entered { get; } = new();

    /// <summary>Set by the test to let the calls go on.</summary>
    internal ManualResetEventSlim Release { get; } = new();

    /// <inheritdoc/>
    public override void ActivateOptions()
    { }

    /// <inheritdoc/>
    public override void Format(TextWriter writer, LoggingEvent loggingEvent)
    {
      Entered.Set();
      Release.Wait(_timeout);
      writer.Write(loggingEvent.RenderedMessage);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      Entered.Dispose();
      Release.Dispose();
    }
  }
}
