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
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using log4net.Appender;
using log4net.Appender.Internal;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// A second <c>ActivateOptions</c> of <see cref="RemoteSyslogAppender"/>.
/// </summary>
[TestFixture]
public sealed class RemoteSyslogReactivationTest
{
  private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

  /// <summary>
  /// Between the old and the new sender a logging call found none, and its event was lost without a report.
  /// </summary>
  [Test]
  public void AnEventLoggedDuringASecondActivationIsSent()
  {
    RecordingErrorHandler errorHandler = new();
    using ParkingAppender appender = new(errorHandler);
    appender.ActivateOptions();
    try
    {
      Task activation = Task.Run(appender.ActivateOptions);
      Assert.That(appender.Entered.Wait(_timeout), Is.True, "the second activation did not connect");
      Task logging = Task.Run(() => appender.DoAppend(
        new LoggingEvent(new() { Level = Level.Info, Message = "during", LoggerName = "Syslog", Domain = "App" })));
      bool hasReturned = logging.Wait(TimeSpan.FromMilliseconds(250));
      appender.Release.Set();

      Assert.That(Task.WaitAll([activation, logging], _timeout), Is.True, "the activation or the logging call did not end");
      Assert.That(hasReturned, Is.False, "the logging call did not wait for the new sender");
      Assert.That(appender.Flush((int)_timeout.TotalMilliseconds), Is.True);
      Assert.That(appender.Second.Sent, Is.EqualTo(new[] { "<14>App: during" }));
      Assert.That(errorHandler.Messages, Is.Empty);
    }
    finally
    {
      appender.Release.Set();
      appender.Close();
    }
  }

  /// <summary>A logging call in flight holds the same lock, so it never meets the closed sender.</summary>
  [Test]
  public void TheOldConnectionIsClosedUnderTheAppenderLock()
  {
    using ParkingAppender appender = new(new RecordingErrorHandler());
    appender.Release.Set();
    appender.ActivateOptions();

    appender.ActivateOptions();
    appender.Close();

    Assert.That(appender.First.WasLockHeldOnDispose, Is.True);
  }

  /// <summary>An appender whose second activation waits before it connects until the test lets it go on.</summary>
  private sealed class ParkingAppender : RemoteSyslogAppender, IDisposable
  {
    private bool _wasActivated;

    /// <summary>Creates an appender that sends to the two recording connections.</summary>
    internal ParkingAppender(IErrorHandler errorHandler)
    {
      First = new(LockObj);
      Second = new(LockObj);
      ErrorHandler = errorHandler;
      RemoteAddress = IPAddress.Loopback;
      Layout = new PatternLayout("%message");
    }

    /// <summary>The connection of the first activation.</summary>
    internal RecordingConnection First { get; }

    /// <summary>The connection of the second activation.</summary>
    internal RecordingConnection Second { get; }

    /// <summary>Set when the second activation is about to connect.</summary>
    internal ManualResetEventSlim Entered { get; } = new();

    /// <summary>Set by the test to let the second activation go on.</summary>
    internal ManualResetEventSlim Release { get; } = new();

    /// <inheritdoc/>
    protected override IUdpConnection CreateUdpConnection()
    {
      if (!_wasActivated)
      {
        _wasActivated = true;
        return First;
      }

      Entered.Set();
      Release.Wait(_timeout);
      return Second;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      Entered.Dispose();
      Release.Dispose();
    }
  }

  /// <summary>A connection that keeps what it was given and notes the lock when it closes.</summary>
  private sealed class RecordingConnection(object lockObj) : IUdpConnection
  {
    /// <summary>The records sent, read only after a flush.</summary>
    internal List<string> Sent { get; } = [];

    /// <summary>Whether the closing thread held the lock, <see langword="null"/> while open.</summary>
    internal bool? WasLockHeldOnDispose { get; private set; }

    /// <inheritdoc/>
    public void Connect(int localPort, IPAddress host, int remotePort)
    { }

    /// <inheritdoc/>
    public Task<int> SendAsync(byte[] datagram, int bytes)
    {
      Sent.Add(Encoding.ASCII.GetString(datagram, 0, bytes));
      return Task.FromResult(bytes);
    }

    /// <inheritdoc/>
    public void Dispose() => WasLockHeldOnDispose ??= Monitor.IsEntered(lockObj);
  }
}
