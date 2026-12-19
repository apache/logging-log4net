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
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

using log4net.Appender;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// The welcome message that <see cref="TelnetAppender"/> sends to a new client.
/// </summary>
[TestFixture]
public sealed class TelnetWelcomeTest
{
  private IDisposable _handler = null!;
  private TcpClient _peer = null!;
  private Socket _accepted = null!;
  private IDisposable _client = null!;

  /// <summary>Creates a handler and a connected client that the handler does not know yet.</summary>
  [SetUp]
  public void SetUp()
  {
    Type handlerType = typeof(TelnetAppender).NonPublicNestedType("SocketHandler");
    _handler = handlerType.Construct<IDisposable>([IPAddress.Loopback, 0, 0]);
    using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    listener.Listen(1);
    _peer = new(IPAddress.Loopback.ToString(), ((IPEndPoint)listener.LocalEndPoint!).Port);
    _accepted = listener.Accept();
    _client = handlerType.NonPublicNestedType("SocketClient").Construct<IDisposable>([_accepted]);
  }

  /// <summary>Closes both ends and the handler.</summary>
  [TearDown]
  public void TearDown()
  {
    _client.Dispose();
    _accepted.Dispose();
    _peer.Dispose();
    _handler.Dispose();
  }

  /// <summary>
  /// The accept thread wrote the welcome message while <c>Send</c> could already write an event to
  /// the same writer, which damaged the records of that client.
  /// </summary>
  [Test]
  public void TheWelcomeMessageIsWrittenUnderTheClientListLock()
  {
    // Send copies the clients under this lock, so while it is held Send cannot reach the client.
    using FirstWriteStream sent = new(_handler.GetFieldValue<object>("_syncRoot"), _handler.GetFieldValue<IList>("_clients"));
    using StreamWriter writer = new(sent);
    _client.SetFieldValue("_writer", writer);

    _handler.Invoke("AddClientAndGreet", [_client, "welcome "]);
    _handler.Invoke("Send", ["event"]);

    Assert.That(sent.WasLockHeld, Is.True);
    Assert.That(sent.WasClientAdded, Is.True, "an event logged in answer to the welcome message would be lost");
    Assert.That(Encoding.UTF8.GetString(sent.ToArray()), Is.EqualTo("welcome event"));
  }

  /// <summary>A client whose welcome message cannot be written is closed and not registered.</summary>
  [Test]
  public void AClientThatCannotBeGreetedIsClosed()
  {
    _accepted.Shutdown(SocketShutdown.Send);

    _handler.Invoke("AddClientAndGreet", [_client, "welcome"]);

    Assert.That(_handler.GetFieldValue<IList>("_clients"), Is.Empty);
    Assert.That(() => _accepted.Available, Throws.TypeOf<ObjectDisposedException>());
  }

  /// <summary>A stream that notes the state of the client list during its first write.</summary>
  private sealed class FirstWriteStream(object syncRoot, IList clients) : MemoryStream
  {
    /// <summary>Whether the writing thread held the lock, <see langword="null"/> before the first write.</summary>
    internal bool? WasLockHeld { get; private set; }

    /// <summary>Whether the list held a client, <see langword="null"/> before the first write.</summary>
    internal bool? WasClientAdded { get; private set; }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
      WasLockHeld ??= Monitor.IsEntered(syncRoot);
      WasClientAdded ??= clients.Count > 0;
      base.Write(buffer, offset, count);
    }
  }
}
