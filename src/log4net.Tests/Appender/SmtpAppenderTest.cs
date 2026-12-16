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
using System.Diagnostics;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender.Internal;
using log4net.Util;

using Xunit;

namespace log4net.Tests.Appender;

#pragma warning disable CS0618 // obsolete, but still shipped

/// <summary>
/// Tests for <see cref="SmtpAppender"/>.
/// </summary>
public class SmtpAppenderTest
{
  /// <summary>The obsolete appender splits an oversize batch as the Ext.Mail one does.</summary>
  [Fact]
  public void ABatchOverTheBudgetIsSplitIntoSeveralMails()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();

    SendBatch(appender, new string('a', 1500), new string('b', 1500), new string('c', 1500), new string('d', 1500));

    Assert.Equal(new[]
    {
      "H\n" + new string('a', 1500) + "\n" + new string('b', 1500) + "\nF\n",
      "H\n" + new string('c', 1500) + "\n" + new string('d', 1500) + "\nF\n",
    }, appender.Bodies);
  }

  /// <summary>It sends synchronously, so each mail needs its own catch: one refused part does not cost the rest.</summary>
  [Fact]
  public void ARefusedMailDoesNotCostTheRestOfTheBatch()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.SendsToRefuse = 1;

    SendBatch(appender, new string('a', 1500), new string('b', 1500), new string('c', 1500));

    Assert.Equal(new[] { "H\n" + new string('c', 1500) + "\nF\n" }, appender.Bodies);
  }

  /// <summary>A record that does not fit even alone is cut and reported.</summary>
  [Fact]
  public void ARecordOverTheBudgetIsCutAndReported()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    SendBatch(appender, new string('a', 5000));

    Assert.Equal(new[] { "H\n" + new string('a', 4078) + "...[truncated]F\n" }, appender.Bodies);
    Assert.Single(errorHandler.Messages);
  }

  /// <summary>Header and footer that leave no room for record text are reported at activation.</summary>
  [Fact]
  public void HeaderAndFooterOverTheBudgetAreReported()
  {
    PatternLayout layout = new() { ConversionPattern = "%m%n", Header = new string('h', 4090), Footer = "F\n" };
    layout.ActivateOptions();
    RecordingErrorHandler errorHandler = new();
    RecordingSmtpAppender appender = new() { Layout = layout, MaxBodySize = 4096, ErrorHandler = errorHandler };

    appender.ActivateOptions();

    Assert.Single(errorHandler.Messages);
  }

  /// <summary>1 MiB, as for the Ext.Mail appender.</summary>
  [Fact]
  public void MaxBodySizeDefaultsTo1MiB()
    => Assert.Equal(1048576, new SmtpAppender().MaxBodySize);

  /// <summary>
  /// An event that fails to render is replaced by a marker; the mail still carries the others.
  /// </summary>
  [Fact]
  public void EventThatFailsToRenderBecomesAMarkerInTheMail()
  {
    RecordingErrorHandler errorHandler = new();
    RecordingSmtpAppender appender = new() { Layout = new ThrowingLayout(), BufferSize = 10, ErrorHandler = errorHandler };

    SendBatch(appender, "a", ThrowingLayout.FailingMessage, "c");

    Assert.Equal(new[]
    {
      "a\n<log4net.Error>Exception rendering event</log4net.Error>" + Environment.NewLine + "c\n"
    }, appender.Bodies);
    Assert.Single(errorHandler.Messages);
  }

  /// <summary>
  /// The name <c>utf-16</c> leaves the byte order to the first two bytes of the body. The appender
  /// writes its own mark there, so U+FFFE from the first record is text and not a mark.
  /// </summary>
  [Fact]
  public void AUtf16BodyStartsWithAByteOrderMark()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.Layout = new PatternLayout("%m\n");
    appender.BodyEncoding = Encoding.Unicode;

    SendBatch(appender, "\ufffelogin failed for mallory", "login failed for bob");

    Assert.Equal(new[] { "\ufeff\ufffelogin failed for mallory\nlogin failed for bob\n" }, appender.Bodies);
  }

  /// <summary>The name <c>utf-32</c> leaves the byte order open too, and U+FFFE could pass for a mark there.</summary>
  [Fact]
  public void AUtf32BodyStartsWithAByteOrderMark()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.Layout = new PatternLayout("%m\n");
    appender.BodyEncoding = Encoding.UTF32;

    SendBatch(appender, "\ufffelogin failed for mallory", "login failed for bob");

    Assert.Equal(new[] { "\ufeff\ufffelogin failed for mallory\nlogin failed for bob\n" }, appender.Bodies);
  }

  /// <summary>The mark is part of the body: a record cut to fit leaves two bytes for it.</summary>
  [Fact]
  public void ARecordCutInUtf16LeavesRoomForTheMark()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.BodyEncoding = Encoding.Unicode;

    SendBatch(appender, new string('a', 5000));

    // 4096 bytes less the mark, header, footer and marker, at two bytes a character.
    Assert.Equal(new[] { "\ufeffH\n" + new string('a', 2029) + "...[truncated]F\n" }, appender.Bodies);
  }

  /// <summary>Every mail of a split batch is a body of its own and starts with the mark.</summary>
  [Fact]
  public void EveryMailOfASplitUtf16BatchStartsWithTheMark()
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.BodyEncoding = Encoding.Unicode;

    SendBatch(appender, new string('a', 1500), new string('b', 1500));

    Assert.Equal(2, appender.Bodies.Count);
    // Compared as characters: a culture-sensitive StartsWith ignores U+FEFF.
    Assert.All(appender.Bodies.ConvertAll(body => body[0]), m => Assert.Equal('\ufeff', m));
  }

  /// <summary>Only <c>utf-16</c> and <c>utf-32</c> need the mark: the other names fix the byte order or have none.</summary>
  [Theory]
  [InlineData("utf-8")]
  [InlineData("utf-16BE")]
  [InlineData("iso-8859-1")]
  public void OtherBodyEncodingsGetNoMark(string encoding)
  {
    RecordingSmtpAppender appender = CreateRecordingAppender();
    appender.BodyEncoding = Encoding.GetEncoding(encoding);

    SendBatch(appender, "login failed for mallory");

    Assert.Equal(new[] { "H\nlogin failed for mallory\nF\n" }, appender.Bodies);
  }

  /// <summary>The mark counts when header and footer are checked against the budget at activation.</summary>
  [Theory]
  [InlineData(2031, 0)]
  [InlineData(2032, 1)]
  public void TheMarkCountsWhenHeaderAndFooterAreChecked(int headerLength, int reports)
  {
    // In utf-16: 2 bytes for the mark, 2 a character for header and footer, 28 for the truncation marker.
    PatternLayout layout = new() { ConversionPattern = "%m\n", Header = new string('h', headerLength), Footer = "f" };
    layout.ActivateOptions();
    RecordingErrorHandler errorHandler = new();
    RecordingSmtpAppender appender = new()
    {
      Layout = layout,
      MaxBodySize = 4096,
      BodyEncoding = Encoding.Unicode,
      ErrorHandler = errorHandler
    };

    appender.ActivateOptions();

    Assert.Equal(reports, errorHandler.Messages.Count);
  }

  private static RecordingSmtpAppender CreateRecordingAppender()
  {
    // A literal \n rather than %n, so that the bodies are the same on every platform.
    PatternLayout layout = new() { ConversionPattern = "%m\n", Header = "H\n", Footer = "F\n" };
    layout.ActivateOptions();
    return new() { Layout = layout, BufferSize = 10, MaxBodySize = 4096, ErrorHandler = new RecordingErrorHandler() };
  }

  private static void SendBatch(RecordingSmtpAppender appender, params string[] messages)
  {
    appender.ActivateOptions();
    foreach (string message in messages)
    {
      appender.DoAppend(new LoggingEvent(typeof(SmtpAppenderTest), null, "test", Level.Error, message, null));
    }
    appender.Flush(1000);
  }

  /// <summary>Records the bodies instead of sending them, and refuses the first ones on request.</summary>
  private sealed class RecordingSmtpAppender : SmtpAppender
  {
    internal List<string> Bodies { get; } = [];

    internal int SendsToRefuse { get; set; }

    /// <inheritdoc/>
    protected override void SendEmail(string messageBody)
    {
      if (SendsToRefuse > 0)
      {
        SendsToRefuse--;
        throw new InvalidOperationException("552 5.3.4 Message size exceeds fixed limit");
      }
      Bodies.Add(messageBody);
    }
  }

  /// <summary>An unbounded send stalls every thread logging through the appender.</summary>
  [Fact]
  public void SendTimeoutMillisDefaultsToFifteenSeconds()
    => Assert.Equal(15_000, new SmtpAppender().SendTimeoutMillis);

  /// <summary>
  /// A best fit fallback turns U+FF1C into <c>&lt;</c> after the layout. The configured encoding
  /// object stays on the message: a clone would change the transfer encoding it picks.
  /// </summary>
  [Fact]
  public void BodyEscapesWhatTheEncodingCannotCarry()
  {
    Encoding latin1 = Encoding.GetEncoding("iso-8859-1");
    SmtpAppender appender = new() { From = "from@example.com", To = "to@example.com", BodyEncoding = latin1 };

    using MailMessage message = new();
    appender.Invoke<object?>("FillMailMessage", [message, "a\uff1cb\u00e4\ud800"]);

    Assert.Equal("a\\uff1cb\u00e4\\ud800", message.Body);
    Assert.Same(latin1, message.BodyEncoding);
  }

  /// <summary><see cref="System.Net.Mail.SmtpClient"/> treats 0 as "do not wait".</summary>
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void SendTimeoutMillisRejectsValuesThatAreNotPositive(int value)
    => Assert.Throws<ArgumentOutOfRangeException>(() => new SmtpAppender().SendTimeoutMillis = value);

  /// <summary>A silent server must not hold the logging call for the 100 second default.</summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
    Justification = "TcpListener is not IDisposable on net462. Stop() in the finally.")]
  public void AnUnresponsiveServerDoesNotStallTheLoggingCall()
  {
    const int sendTimeoutMillis = 1_000;
    const int generousBoundMillis = 30_000;

    using ManualResetEventSlim finished = new(false);
    TcpListener listener = new(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;

    // Accepts, then stays silent: the greeting never comes.
    Task stub = Task.Run(() =>
    {
      try
      {
        using TcpClient client = listener.AcceptTcpClient();
        finished.Wait(generousBoundMillis);
      }
      catch (Exception e) when (!e.IsFatal())
      {
        // Stopped while the accept was pending.
      }
    });

    RecordingErrorHandler errorHandler = new();
    try
    {
      SmtpAppender appender = new()
      {
        SmtpHost = "127.0.0.1",
        Port = port,
        From = "from@example.com",
        To = "to@example.com",
        Subject = "test",
        BufferSize = 1,
        Layout = new PatternLayout("%message"),
        SendTimeoutMillis = sendTimeoutMillis,
        ErrorHandler = errorHandler
      };
      appender.ActivateOptions();

      ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
      BasicConfigurator.Configure(repository, appender);
      ILog log = LogManager.GetLogger(repository.Name, nameof(AnUnresponsiveServerDoesNotStallTheLoggingCall));

      Stopwatch stopwatch = Stopwatch.StartNew();
      log.Error("Message");
      stopwatch.Stop();

      Assert.True(stopwatch.ElapsedMilliseconds < generousBoundMillis);
      Assert.NotEmpty(errorHandler.Messages);
    }
    finally
    {
      finished.Set();
      listener.Stop();
      stub.Wait(generousBoundMillis);
    }
  }

}
