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
using System.Net.Mail;
using System.Text;
using log4net.Core;
using log4net.Ext.Mail.Appender;
using log4net.Layout;
using log4net.Tests.Appender.Internal;
using MailKit.Security;
using MimeKit;
using Xunit;

namespace log4net.Ext.Mail.Tests.Appender;

/// <summary>
/// Unit tests for the MailKit based <see cref="SmtpAppender"/>. No mail leaves the
/// process: every test drives a <see cref="FakeSmtpTransport"/>.
/// </summary>
public sealed class SmtpAppenderTest : IDisposable
{
  /// <summary>
  /// An <see cref="IErrorHandler"/> that collects what the appender reported.
  /// </summary>
  private sealed class SilentErrorHandler : IErrorHandler
  {
    private readonly StringBuilder _buffer = new();

    public string Message => _buffer.ToString();

    public void Error(string message) => _buffer.Append(message + '\n');

    public void Error(string message, Exception e) => _buffer.Append(message + '\n' + e.Message + '\n');

    public void Error(string message, Exception? e, ErrorCode errorCode)
      => _buffer.Append(message + '\n' + e?.Message + '\n');
  }

  private readonly FakeSmtpTransport _transport = new();
  private readonly SilentErrorHandler _errorHandler = new();

  /// <inheritdoc/>
  public void Dispose() => _transport.Dispose();

  /// <summary>
  /// Creates an appender wired to <see cref="_transport"/> with the minimum required options,
  /// configured so that every appended event is sent immediately.
  /// </summary>
  private SmtpAppender CreateAppender(string? header = null, string? footer = null)
  {
    PatternLayout layout = new() { ConversionPattern = "%m%n", Header = header, Footer = footer };
    layout.ActivateOptions();

    return new(() => _transport)
    {
      Layout = layout,
      ErrorHandler = _errorHandler,
      SmtpHost = "mail.example.com",
      From = "from@example.com",
      To = "to@example.com",
      Subject = "subject",
      // BufferSize of 1 makes BufferingAppenderSkeleton send each event straight away.
      BufferSize = 1,
    };
  }

  private static LoggingEvent CreateEvent(string message)
    => new(new LoggingEventData
    {
      LoggerName = "TestLogger",
      Level = Level.Error,
      Message = message,
      TimeStampUtc = DateTime.UtcNow,
    });

  /// <summary>
  /// Activates the appender and appends a single event, which triggers one send.
  /// </summary>
  private static void Append(SmtpAppender appender, string message = "log message")
  {
    appender.ActivateOptions();
    appender.DoAppend(CreateEvent(message));
    // Sending is asynchronous.
    appender.Flush(FlushTimeoutMillis);
  }

  private const int FlushTimeoutMillis = 30_000;

  [Fact]
  public void SendsOneMailPerEventWhenNotBuffering()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    Assert.Empty(_errorHandler.Message);
    Assert.Single(_transport.SentMails);
  }

  [Fact]
  public void ConnectsToConfiguredHostAndPort()
  {
    SmtpAppender appender = CreateAppender();
    appender.SmtpHost = "smtp.internal";
    appender.Port = 2525;

    Append(appender);

    Assert.Equal("smtp.internal", _transport.ConnectedHost);
    Assert.Equal(2525, _transport.ConnectedPort);
  }

  [Fact]
  public void DefaultPortIs25()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    Assert.Equal(25, _transport.ConnectedPort);
  }

  [Fact]
  public void ConnectAuthenticateSendDisconnectHappenInOrder()
  {
    SmtpAppender appender = CreateAppender();
    appender.Authentication = SmtpAppender.SmtpAuthentication.Basic;
    appender.Username = "user";
    appender.Password = "secret";

    Append(appender);

    Assert.Equal(new[] { "Connect", "Authenticate", "Send", "Disconnect", "Dispose" }, _transport.Calls);
  }

  [Fact]
  public void DoesNotAuthenticateWhenAuthenticationIsNone()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    Assert.False(_transport.IsAuthenticated);
    Assert.DoesNotContain("Authenticate", _transport.Calls);
  }

  [Fact]
  public void BasicAuthenticationPassesUsernameAndPassword()
  {
    SmtpAppender appender = CreateAppender();
    appender.Authentication = SmtpAppender.SmtpAuthentication.Basic;
    appender.Username = "user";
    appender.Password = "secret";

    Append(appender);

    Assert.Null(_transport.SaslMechanism);
    NetworkCredential credential = (NetworkCredential)_transport.Credentials!;
    Assert.Equal("user", credential.UserName);
    Assert.Equal("secret", credential.Password);
  }

  [Fact]
  public void NtlmAuthenticationUsesTheNtlmSaslMechanism()
  {
    SmtpAppender appender = CreateAppender();
    appender.Authentication = SmtpAppender.SmtpAuthentication.Ntlm;
    appender.Username = "user";
    appender.Password = "secret";

    Append(appender);

    Assert.Null(_transport.Credentials);
    Assert.IsAssignableFrom<SaslMechanismNtlm>(_transport.SaslMechanism);
    Assert.Equal("user", _transport.SaslMechanism!.Credentials.GetCredential(null, null).UserName);
  }

  /// <summary>An operator who configures nothing must not get a cleartext session.</summary>
  [Fact]
  public void TransportSecurityDefaultsToRequired()
    => Assert.Equal(SmtpTransportSecurity.Required, CreateAppender().TransportSecurity);

  /// <summary>The shorthand follows the default of the property it stands for.</summary>
  [Fact]
  public void EnableSslDefaultsToTrue()
    => Assert.True(CreateAppender().EnableSsl);

  /// <summary>
  /// The default port is 25, so the default must mean mandatory STARTTLS, not the downgradable Auto.
  /// </summary>
  [Fact]
  public void TheDefaultConnectionRequiresStartTls()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    Assert.Equal(SecureSocketOptions.StartTls, _transport.SecureSocketOptions);
  }

  [Fact]
  public void EnableSslOffConnectsWithoutTransportSecurity()
  {
    SmtpAppender appender = CreateAppender();
    appender.EnableSsl = false;

    Append(appender);

    Assert.Equal(SecureSocketOptions.None, _transport.SecureSocketOptions);
  }

  /// <summary>
  /// Port 465 is implicit TLS: the session is encrypted before the SMTP greeting, so STARTTLS is
  /// never offered there and must not be demanded.
  /// </summary>
  [Fact]
  public void EnableSslOnPort465UsesImplicitTls()
  {
    SmtpAppender appender = CreateAppender();
    appender.EnableSsl = true;
    appender.Port = 465;

    Append(appender);

    Assert.Equal(SecureSocketOptions.SslOnConnect, _transport.SecureSocketOptions);
  }

  /// <summary>
  /// A server doing implicit TLS on a port other than 465 cannot be reached with Required, which
  /// would try to negotiate STARTTLS there.
  /// </summary>
  [Fact]
  public void ImplicitTlsUsesSslOnConnectRegardlessOfThePort()
  {
    SmtpAppender appender = CreateAppender();
    appender.TransportSecurity = SmtpTransportSecurity.ImplicitTls;
    appender.Port = 8465;

    Append(appender);

    Assert.Equal(SecureSocketOptions.SslOnConnect, _transport.SecureSocketOptions);
  }

  /// <summary>
  /// Opportunistic transport security stays available, but only for an operator who asks for it.
  /// </summary>
  [Fact]
  public void StartTlsWhenAvailableIsOpportunistic()
  {
    SmtpAppender appender = CreateAppender();
    appender.TransportSecurity = SmtpTransportSecurity.StartTlsWhenAvailable;

    Append(appender);

    Assert.Equal(SecureSocketOptions.StartTlsWhenAvailable, _transport.SecureSocketOptions);
  }

  /// <summary>
  /// EnableSsl and TransportSecurity are the same setting, so they cannot disagree.
  /// </summary>
  [Fact]
  public void EnableSslIsAShorthandForTransportSecurity()
  {
    SmtpAppender appender = CreateAppender();

    appender.EnableSsl = false;
    Assert.Equal(SmtpTransportSecurity.None, appender.TransportSecurity);

    appender.EnableSsl = true;
    Assert.Equal(SmtpTransportSecurity.Required, appender.TransportSecurity);

    appender.TransportSecurity = SmtpTransportSecurity.StartTlsWhenAvailable;
    Assert.True(appender.EnableSsl);

    appender.TransportSecurity = SmtpTransportSecurity.None;
    Assert.False(appender.EnableSsl);
  }

  /// <summary>A best fit fallback turns U+FF1C into <c>&lt;</c> after the layout. The charset stays.</summary>
  [Fact]
  public void BodyEscapesWhatTheEncodingCannotCarry()
  {
    SmtpAppender appender = CreateAppender();
    appender.BodyEncoding = Encoding.GetEncoding("iso-8859-1");

    Append(appender, "a\uff1cb\u00e4");

    Assert.StartsWith("a\\uff1cb\u00e4", _transport.SentMails[0].Body, StringComparison.Ordinal);
    Assert.Equal("iso-8859-1", _transport.SentMails[0].BodyCharset);
  }

  [Fact]
  public void BodyContainsTheRenderedEvent()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender, "something broke");

    Assert.Contains("something broke", _transport.SentMails[0].Body, StringComparison.Ordinal);
  }

  [Fact]
  public void BodyIsWrappedInLayoutHeaderAndFooter()
  {
    SmtpAppender appender = CreateAppender(header: "<<HEADER>>", footer: "<<FOOTER>>");

    Append(appender, "the event");

    string body = _transport.SentMails[0].Body;
    Assert.StartsWith("<<HEADER>>", body, StringComparison.Ordinal);
    Assert.Contains("the event", body, StringComparison.Ordinal);
    Assert.EndsWith("<<FOOTER>>", body, StringComparison.Ordinal);
  }

  [Fact]
  public void BodyUsesTheConfiguredEncoding()
  {
    SmtpAppender appender = CreateAppender();
    appender.BodyEncoding = Encoding.UTF8;

    Append(appender, "weißes Schönwetter");

    SentMail mail = _transport.SentMails[0];
    Assert.Equal("utf-8", mail.BodyCharset);
    Assert.Contains("weißes Schönwetter", mail.Body, StringComparison.Ordinal);
  }

  [Fact]
  public void SubjectIsSet()
  {
    SmtpAppender appender = CreateAppender();
    appender.Subject = "error in production";

    Append(appender);

    Assert.Equal("error in production", _transport.SentMails[0].Subject);
  }

  [Fact]
  public void SubjectUsesTheConfiguredEncoding()
  {
    SmtpAppender appender = CreateAppender();
    appender.Subject = "Störung im Betrieb";
    appender.SubjectEncoding = Encoding.UTF8;

    Append(appender);

    SentMail mail = _transport.SentMails[0];
    Assert.Equal("Störung im Betrieb", mail.Subject);
    // A non-ASCII subject must be transfer-encoded, naming the configured charset.
    Assert.Contains("utf-8", mail.RawSubjectHeader.ToLowerInvariant(), StringComparison.Ordinal);
  }

  [Fact]
  public void FromAndToAreSet()
  {
    SmtpAppender appender = CreateAppender();
    appender.From = "logger@example.com";
    appender.To = "ops@example.com";

    Append(appender);

    SentMail mail = _transport.SentMails[0];
    Assert.Equal(new[] { "logger@example.com" }, mail.From);
    Assert.Equal(new[] { "ops@example.com" }, mail.To);
  }

  [Fact]
  public void CcAndBccAreOmittedWhenNotConfigured()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    SentMail mail = _transport.SentMails[0];
    Assert.Empty(mail.Cc);
    Assert.Empty(mail.Bcc);
    Assert.Empty(mail.ReplyTo);
  }

  [Fact]
  public void ReplyToIsSet()
  {
    SmtpAppender appender = CreateAppender();
    appender.ReplyTo = "noreply@example.com";

    Append(appender);

    Assert.Equal(new[] { "noreply@example.com" }, _transport.SentMails[0].ReplyTo);
  }

  [Fact]
  public void CommaDelimitedRecipientsAreAllAdded()
  {
    SmtpAppender appender = CreateAppender();
    appender.To = "a@example.com,b@example.com";
    appender.Cc = "c@example.com, d@example.com";
    appender.Bcc = "e@example.com,f@example.com";

    Append(appender);

    SentMail mail = _transport.SentMails[0];
    Assert.Equal(new[] { "a@example.com", "b@example.com" }, mail.To);
    Assert.Equal(new[] { "c@example.com", "d@example.com" }, mail.Cc);
    Assert.Equal(new[] { "e@example.com", "f@example.com" }, mail.Bcc);
  }

  [Fact]
  public void SemicolonDelimitedRecipientsAreAllAdded()
  {
    SmtpAppender appender = CreateAppender();
    appender.To = "a@example.com;b@example.com";
    appender.Bcc = "e@example.com; f@example.com";

    Append(appender);

    SentMail mail = _transport.SentMails[0];
    Assert.Equal(new[] { "a@example.com", "b@example.com" }, mail.To);
    Assert.Equal(new[] { "e@example.com", "f@example.com" }, mail.Bcc);
  }

  [Fact]
  public void DisplayNamesContainingCommasSurviveParsing()
  {
    SmtpAppender appender = CreateAppender();
    appender.To = "\"Doe, John\" <john@example.com>, jane@example.com";

    Append(appender);

    Assert.Equal(new[] { "john@example.com", "jane@example.com" }, _transport.SentMails[0].To);
  }

  [Fact]
  public void LeadingAndTrailingSeparatorsAreTrimmedFromRecipients()
  {
    SmtpAppender appender = CreateAppender();
    appender.To = ",to@example.com;";
    appender.Cc = ";cc@example.com,";
    appender.Bcc = ",bcc@example.com,";

    Assert.Equal("to@example.com", appender.To);
    Assert.Equal("cc@example.com", appender.Cc);
    Assert.Equal("bcc@example.com", appender.Bcc);
  }

  [Theory]
  [InlineData(MailPriority.Low, MessagePriority.NonUrgent)]
  [InlineData(MailPriority.Normal, MessagePriority.Normal)]
  [InlineData(MailPriority.High, MessagePriority.Urgent)]
  public void PriorityIsMappedOntoTheMimePriorityHeader(MailPriority configured, MessagePriority expected)
  {
    SmtpAppender appender = CreateAppender();
    appender.Priority = configured;

    Append(appender);

    Assert.Equal(expected, _transport.SentMails[0].Priority);
  }

  [Fact]
  public void DefaultPriorityIsNormal()
  {
    SmtpAppender appender = CreateAppender();

    Assert.Equal(MailPriority.Normal, appender.Priority);
  }

  [Fact]
  public void TransportIsDisconnectedAndDisposedAfterSending()
  {
    SmtpAppender appender = CreateAppender();

    Append(appender);

    Assert.True(_transport.DisconnectedWithQuit);
    Assert.False(_transport.IsConnected);
    Assert.True(_transport.IsDisposed);
  }

  [Fact]
  public void TransportIsDisconnectedAndDisposedWhenSendingFails()
  {
    SmtpAppender appender = CreateAppender();
    _transport.SendException = new InvalidOperationException("relay refused");

    Append(appender);

    Assert.Contains("Disconnect", _transport.Calls);
    Assert.True(_transport.IsDisposed);
  }

  [Fact]
  public void SendFailureIsReportedToTheErrorHandlerAndNotThrown()
  {
    SmtpAppender appender = CreateAppender();
    _transport.SendException = new InvalidOperationException("relay refused");

    Append(appender);

    Assert.Contains("Failed to send a message.", _errorHandler.Message, StringComparison.Ordinal);
    Assert.Contains("relay refused", _errorHandler.Message, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(nameof(SmtpAppender.SmtpHost))]
  [InlineData(nameof(SmtpAppender.From))]
  [InlineData(nameof(SmtpAppender.To))]
  public void MissingRequiredOptionIsReportedToTheErrorHandler(string option)
  {
    SmtpAppender appender = CreateAppender();
    switch (option)
    {
      case nameof(SmtpAppender.SmtpHost):
        appender.SmtpHost = null;
        break;
      case nameof(SmtpAppender.From):
        appender.From = null;
        break;
      default:
        appender.To = null;
        break;
    }

    Append(appender);

    Assert.Empty(_transport.SentMails);
    Assert.Contains(option, _errorHandler.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void EachSendUsesAFreshTransport()
  {
    List<FakeSmtpTransport> transports = [];
    PatternLayout layout = new() { ConversionPattern = "%m%n" };
    layout.ActivateOptions();
    SmtpAppender appender = new(() =>
    {
      FakeSmtpTransport transport = new();
      transports.Add(transport);
      return transport;
    })
    {
      Layout = layout,
      ErrorHandler = _errorHandler,
      SmtpHost = "mail.example.com",
      From = "from@example.com",
      To = "to@example.com",
      BufferSize = 1,
    };
    appender.ActivateOptions();

    appender.DoAppend(CreateEvent("first"));
    appender.DoAppend(CreateEvent("second"));
    appender.Flush(FlushTimeoutMillis);

    Assert.Equal(2, transports.Count);
    Assert.Contains("first", transports[0].SentMails[0].Body, StringComparison.Ordinal);
    Assert.Contains("second", transports[1].SentMails[0].Body, StringComparison.Ordinal);
  }

  [Fact]
  public void BufferedEventsAreSentInASingleMail()
  {
    SmtpAppender appender = CreateAppender();
    appender.BufferSize = 10;
    appender.ActivateOptions();

    appender.DoAppend(CreateEvent("one"));
    appender.DoAppend(CreateEvent("two"));
    appender.DoAppend(CreateEvent("three"));
    Assert.Empty(_transport.SentMails); // the buffer is not full yet

    Assert.True(appender.Flush(FlushTimeoutMillis));

    Assert.Single(_transport.SentMails);
    string body = _transport.SentMails[0].Body;
    Assert.Contains("one", body, StringComparison.Ordinal);
    Assert.Contains("two", body, StringComparison.Ordinal);
    Assert.Contains("three", body, StringComparison.Ordinal);
  }

  /// <summary>
  /// SMTP allows a CR only before LF. A lone CR from content goes out quoted-printable as <c>=0D</c>, so a
  /// strict relay accepts the mail, and comes back as CR.
  /// </summary>
  [Theory]
  [InlineData("login failed for user mallory\rx")] // ALoneCarriageReturn
  [InlineData("a line\r.and a dot after it")] // ADotAfterALoneCarriageReturn
  public void ALoneCarriageReturnDoesNotReachTheWireBare(string message)
  {
    SmtpAppender appender = CreateAppender();

    Append(appender, message);

    Assert.Single(_transport.SentMails);
    Assert.False(_transport.SentMails[0].HasBareCarriageReturn());
    Assert.Equal(ContentEncoding.QuotedPrintable, _transport.SentMails[0].BodyTransferEncoding);
    Assert.Contains(message, _transport.SentMails[0].Body, StringComparison.Ordinal);
  }

  /// <summary>
  /// In UTF-16 the bytes of CR and LF occur inside other characters, which quoted-printable would treat as
  /// line breaks: such a body goes out base64.
  /// </summary>
  [Theory]
  [InlineData("utf-16")] // Utf16
  [InlineData("utf-32")] // Utf32
  [InlineData("utf-32BE")] // Utf32BigEndian
  [InlineData("unicodeFFFE")] // Utf16BigEndian
  public void AUtf16OrUtf32BodyGoesOutBase64(string encoding)
  {
    SmtpAppender appender = CreateAppender();
    appender.BodyEncoding = Encoding.GetEncoding(encoding);

    Append(appender, "a\rb \u0a41");

    Assert.False(_transport.SentMails[0].HasBareCarriageReturn());
    Assert.Equal(ContentEncoding.Base64, _transport.SentMails[0].BodyTransferEncoding);
    Assert.Contains("a\rb \u0a41", _transport.SentMails[0].Body, StringComparison.Ordinal);
  }

  /// <summary>
  /// The name <c>utf-16</c> leaves the byte order to the first two bytes of the body. The appender
  /// writes its own mark there, so U+FFFE from the first record is text and not a mark.
  /// </summary>
  [Fact]
  public void AUtf16BodyStartsWithAByteOrderMark()
  {
    SmtpAppender appender = CreateAppender();
    appender.BodyEncoding = Encoding.Unicode;

    Append(appender, "\ufffelogin failed for mallory");

    using System.IO.MemoryStream raw = new(_transport.SentMails[0].Raw);
    using MimeMessage received = MimeMessage.Load(raw, TestContext.Current.CancellationToken);
    using System.IO.MemoryStream content = new();
    ((TextPart)received.Body!).Content!.DecodeTo(content, TestContext.Current.CancellationToken);
    byte[] expected = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("\ufffelogin failed for mallory" + Environment.NewLine)];
    Assert.Equal("utf-16", _transport.SentMails[0].BodyCharset, ignoreCase: true);
    Assert.Equal(expected, content.ToArray());
  }

  /// <summary>The name <c>utf-32</c> leaves the byte order open too, and U+FFFE could pass for a mark there.</summary>
  [Fact]
  public void AUtf32BodyStartsWithAByteOrderMark()
  {
    SmtpAppender appender = CreateAppender();
    appender.BodyEncoding = Encoding.UTF32;

    Append(appender, "\ufffelogin failed for mallory");

    using System.IO.MemoryStream raw = new(_transport.SentMails[0].Raw);
    using MimeMessage received = MimeMessage.Load(raw, TestContext.Current.CancellationToken);
    using System.IO.MemoryStream content = new();
    ((TextPart)received.Body!).Content!.DecodeTo(content, TestContext.Current.CancellationToken);
    byte[] expected = [0xFF, 0xFE, 0, 0, .. Encoding.UTF32.GetBytes("\ufffelogin failed for mallory" + Environment.NewLine)];
    Assert.Equal("utf-32", _transport.SentMails[0].BodyCharset, ignoreCase: true);
    Assert.Equal(expected, content.ToArray());
  }

  /// <summary>1 MiB stays under the 10 MB limit of common servers even when quoted-printable triples it.</summary>
  [Fact]
  public void MaxBodySizeDefaultsTo1MiB()
    => Assert.Equal(1048576, CreateAppender().MaxBodySize);

  /// <summary>Below 4096 header and footer would crowd out the records.</summary>
  [Fact]
  public void MaxBodySizeRejectsValuesBelow4096()
    => Assert.Throws<ArgumentOutOfRangeException>(() => CreateAppender().MaxBodySize = 4095);

  /// <summary>
  /// A server refuses an oversize mail as a whole, so a batch over the budget goes out as several
  /// mails, each with header and footer.
  /// </summary>
  [Fact]
  public void ABatchOverTheBudgetIsSplitIntoSeveralMails()
  {
    SmtpAppender appender = CreateBatchAppender();

    SendBatch(appender, new string('a', 1500), new string('b', 1500), new string('c', 1500), new string('d', 1500));

    Assert.Equal(2, _transport.SentMails.Count);
    Assert.Equal(Body(new string('a', 1500), new string('b', 1500)), Lf(_transport.SentMails[0].Body));
    Assert.Equal(Body(new string('c', 1500), new string('d', 1500)), Lf(_transport.SentMails[1].Body));
    Assert.Empty(_errorHandler.Message);
  }

  /// <summary>A record that does not fit even alone is cut and reported.</summary>
  [Fact]
  public void ARecordOverTheBudgetIsCutAndReported()
  {
    SmtpAppender appender = CreateBatchAppender();

    SendBatch(appender, new string('a', 5000));

    // 4096 bytes less header, footer and the 14 byte marker.
    Assert.Single(_transport.SentMails);
    Assert.Equal("H\n" + new string('a', 4078) + "...[truncated]F\n", Lf(_transport.SentMails[0].Body));
    Assert.Contains("Truncated 1 logging event", _errorHandler.Message, StringComparison.Ordinal);
  }

  /// <summary>The budget counts bytes in the body's own encoding, not in UTF-8.</summary>
  [Fact]
  public void TheBudgetCountsInTheBodyEncoding()
  {
    SmtpAppender appender = CreateBatchAppender();
    appender.BodyEncoding = Encoding.GetEncoding("iso-8859-1");

    // 1501 bytes per record in Latin-1, 3001 in UTF-8: two fit one mail only in Latin-1.
    SendBatch(appender, new string('\u00e4', 1500), new string('\u00e4', 1500));

    Assert.Single(_transport.SentMails);
  }

  /// <summary>Each mail is sent on its own: one refused part does not cost the rest of the batch.</summary>
  [Fact]
  public void ARefusedMailDoesNotCostTheRestOfTheBatch()
  {
    SmtpAppender appender = CreateBatchAppender();
    _transport.SendsToRefuse = 1;

    SendBatch(appender, new string('a', 1500), new string('b', 1500), new string('c', 1500));

    Assert.Single(_transport.SentMails);
    Assert.Equal(Body(new string('c', 1500)), Lf(_transport.SentMails[0].Body));
  }

  /// <summary>
  /// Header and footer that leave no room for record text are reported at activation, and every
  /// record then goes out as the marker alone rather than losing the batch.
  /// </summary>
  [Fact]
  public void HeaderAndFooterOverTheBudgetAreReportedAndTheMarkerIsSent()
  {
    SmtpAppender appender = CreateAppender(header: new string('h', 4090), footer: "F\n");
    appender.BufferSize = 10;
    appender.MaxBodySize = 4096;

    // 4 bytes are left for records: too few for this one and its marker.
    SendBatch(appender, new string('x', 10));

    Assert.Contains("no room", _errorHandler.Message, StringComparison.Ordinal);
    Assert.Single(_transport.SentMails);
    Assert.Equal(new string('h', 4090) + "...[truncated]F\n", Lf(_transport.SentMails[0].Body));
  }

  private SmtpAppender CreateBatchAppender()
  {
    SmtpAppender appender = CreateAppender(header: "H\n", footer: "F\n");
    appender.BufferSize = 10;
    appender.MaxBodySize = 4096;
    return appender;
  }

  private static void SendBatch(SmtpAppender appender, params string[] messages)
  {
    appender.ActivateOptions();
    foreach (string message in messages)
    {
      appender.DoAppend(CreateEvent(message));
    }
    Assert.True(appender.Flush(FlushTimeoutMillis));
  }

  /// <summary>
  /// An event that fails to render is replaced by a marker; the mail still carries the others.
  /// </summary>
  [Fact]
  public void EventThatFailsToRenderBecomesAMarkerInTheMail()
  {
    SmtpAppender appender = CreateBatchAppender();
    appender.Layout = new ThrowingLayout();

    SendBatch(appender, "a", ThrowingLayout.FailingMessage, "c");

    Assert.Single(_transport.SentMails);
    Assert.Equal("a\n<log4net.Error>Exception rendering event</log4net.Error>\nc\n", Lf(_transport.SentMails[0].Body));
    Assert.Contains("layout failed", _errorHandler.Message, StringComparison.Ordinal);
  }

  /// <summary>MimeKit and <c>%n</c> write <c>\r\n</c> on Windows; the tests compare with <c>\n</c>.</summary>
  private static string Lf(string body) => body.Replace("\r\n", "\n", StringComparison.Ordinal);

  private static string Body(params string[] messages) => "H\n" + string.Join("\n", messages) + "\n" + "F\n";

  [Fact]
  public void RequiresALayout()
  {
    PatternLayout layout = new() { ConversionPattern = "%m%n" };
    layout.ActivateOptions();
    SmtpAppender appender = new(() => _transport)
    {
      ErrorHandler = _errorHandler,
      SmtpHost = "mail.example.com",
      From = "from@example.com",
      To = "to@example.com",
      BufferSize = 1,
    };
    appender.ActivateOptions();

    appender.DoAppend(CreateEvent("no layout"));
    appender.Flush(FlushTimeoutMillis);

    Assert.Empty(_transport.SentMails);
    Assert.NotEmpty(_errorHandler.Message);
  }

  [Fact]
  public void NullTransportFactoryIsRejected()
    => Assert.Throws<ArgumentNullException>(() => new SmtpAppender(null!));

  [Fact]
  public void DefaultConstructorUsesTheMailKitTransport()
  {
    // Nothing is sent here; this only pins down that the log4net-configurable
    // parameterless constructor exists and produces a usable appender.
    SmtpAppender appender = new();

    Assert.Equal(25, appender.Port);
    Assert.Equal(SmtpAppender.SmtpAuthentication.None, appender.Authentication);
    Assert.Equal(Encoding.UTF8, appender.SubjectEncoding);
    Assert.Equal(Encoding.UTF8, appender.BodyEncoding);
    Assert.True(appender.EnableSsl);
  }

  /// <summary>An unbounded send stalls every thread logging through the appender.</summary>
  [Fact]
  public void SendTimeoutMillisDefaultsToFifteenSeconds()
    => Assert.Equal(15_000, CreateAppender().SendTimeoutMillis);

  /// <summary>Neither 0 nor a negative value is a usable deadline.</summary>
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void SendTimeoutMillisRejectsValuesThatAreNotPositive(int value)
    => Assert.Throws<ArgumentOutOfRangeException>(() => CreateAppender().SendTimeoutMillis = value);

  /// <summary>MailKit needs it too, for the reads and writes between the cancellation checks.</summary>
  [Fact]
  public void TheTimeoutReachesTheTransport()
  {
    const int sendTimeoutMillis = 1_234;
    SmtpAppender appender = CreateAppender();
    appender.SendTimeoutMillis = sendTimeoutMillis;

    Append(appender);

    Assert.Equal(sendTimeoutMillis, _transport.Timeout);
  }

  /// <summary>
  /// One deadline covers the whole send, not one operation: every call that takes a token gets the
  /// same one. Not caught here, being timing properties: one source re-armed before each call, and
  /// a deadline that ignores <see cref="SmtpAppender.SendTimeoutMillis"/>.
  /// </summary>
  [Theory]
  [InlineData(SmtpAppender.SmtpAuthentication.Ntlm)]
  [InlineData(SmtpAppender.SmtpAuthentication.Basic)]
  public void OneDeadlineCoversTheWholeSend(SmtpAppender.SmtpAuthentication authentication)
  {
    SmtpAppender appender = CreateAppender();
    appender.Authentication = authentication;
    appender.Username = "user";
    appender.Password = "secret";

    Append(appender);

    Assert.Equal(new[] { "Connect", "Authenticate", "Send", "Disconnect", "Dispose" }, _transport.Calls);
    Assert.Equal(3, _transport.Tokens.Count);
    Assert.All(_transport.Tokens, token => Assert.Equal(_transport.Tokens[0], token));
    Assert.True(_transport.Tokens[0].CanBeCanceled);
  }

  /// <summary>
  /// The deadline stops a send that does not finish. The fake waits for the token, so a timer that
  /// fires late on a busy machine only delays the test.
  /// </summary>
  [Fact]
  public void TheDeadlineStopsASendThatDoesNotFinish()
  {
    SmtpAppender appender = CreateAppender();
    appender.SendTimeoutMillis = 300;
    _transport.SendWaitsForTheDeadline = true;

    Append(appender);

    Assert.Empty(_transport.SentMails);
    Assert.Contains("Failed to send a message.", _errorHandler.Message, StringComparison.Ordinal);
    Assert.Equal(new[] { "Send" }, _transport.CancelledCalls);
  }

  /// <summary>Bounded, so an unreachable server cannot grow the queue without limit.</summary>
  [Fact]
  public void SendQueueSizeDefaultsTo500()
    => Assert.Equal(500, CreateAppender().SendQueueSize);

  /// <summary>The longest a logging call waits when the queue is full.</summary>
  [Fact]
  public void EnqueueTimeoutMillisDefaultsTo5000()
    => Assert.Equal(5_000, CreateAppender().EnqueueTimeoutMillis);

  /// <summary>A queue with no room for anything cannot work.</summary>
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void SendQueueSizeRejectsValuesThatAreNotPositive(int value)
    => Assert.Throws<ArgumentOutOfRangeException>("value", () => CreateAppender().SendQueueSize = value);

  /// <summary>0 is allowed and never waits, a negative wait is meaningless.</summary>
  [Fact]
  public void EnqueueTimeoutMillisRejectsANegativeValue()
    => Assert.Throws<ArgumentOutOfRangeException>(() => CreateAppender().EnqueueTimeoutMillis = -1);
}
