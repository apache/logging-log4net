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
using System.Text;

using System.Net.Mail;
using log4net.Appender.Internal;
using log4net.Core;
using log4net.Util;

namespace log4net.Appender;

/// <summary>
/// Send an e-mail when a specific logging event occurs, typically on errors 
/// or fatal errors.
/// </summary>
/// <remarks>
/// <para>
/// The number of logging events delivered in this e-mail depend on
/// the value of <see cref="BufferingAppenderSkeleton.BufferSize"/> option. The
/// <see cref="SmtpAppender"/> keeps only the last
/// <see cref="BufferingAppenderSkeleton.BufferSize"/> logging events in its 
/// cyclic buffer. This keeps memory requirements at a reasonable level while 
/// still delivering useful application context.
/// </para>
/// <para>
/// Authentication is supported by setting the <see cref="Authentication"/> property to
/// either <see cref="SmtpAuthentication.Basic"/> or <see cref="SmtpAuthentication.Ntlm"/>.
/// If using <see cref="SmtpAuthentication.Basic"/> authentication then the <see cref="Username"/>
/// and <see cref="Password"/> properties must also be set.
/// </para>
/// <para>
/// To set the SMTP server port use the <see cref="Port"/> property. The default port is 25.
/// </para>
/// <para>
/// This appender is deprecated, because <see cref="System.Net.Mail.SmtpClient"/> is no longer
/// recommended by Microsoft. Use the MailKit based <c>SmtpAppender</c> from
/// <c>log4net.Ext.Mail</c> instead.
/// </para>
/// </remarks>
/// <author>Nicko Cadell</author>
/// <author>Gert Driesen</author>
[Obsolete("""
  SmtpAppender sends through System.Net.Mail.SmtpClient, which Microsoft no longer recommends.
  Use the MailKit based SmtpAppender from log4net.Ext.Mail instead, see
  https://logging.apache.org/log4net/manual/configuration/appenders/smtpappender.html
  """)]
public class SmtpAppender : BufferingAppenderSkeleton
{
  /// <summary>
  /// Default constructor
  /// </summary>
  /// <remarks>
  /// <para>
  /// Default constructor
  /// </para>
  /// </remarks>
  public SmtpAppender()
  {
  }

  /// <summary>
  /// Gets or sets a comma-delimited list of recipient e-mail addresses.
  /// </summary>
  public string? To
  {
    get => _to;
    set => _to = MaybeTrimSeparators(value);
  }

  /// <summary>
  /// Gets or sets a comma-delimited list of recipient e-mail addresses 
  /// that will be carbon copied.
  /// </summary>
  public string? Cc
  {
    get => _cc;
    set => _cc = MaybeTrimSeparators(value);
  }

  /// <summary>
  /// Gets or sets a semicolon-delimited list of recipient e-mail addresses
  /// that will be blind carbon copied.
  /// </summary>
  /// <value>
  /// A semicolon-delimited list of e-mail addresses.
  /// </value>
  /// <remarks>
  /// <para>
  /// A semicolon-delimited list of recipient e-mail addresses.
  /// </para>
  /// </remarks>
  public string? Bcc
  {
    get => _bcc;
    set => _bcc = MaybeTrimSeparators(value);
  }

  /// <summary>
  /// Gets or sets the e-mail address of the sender.
  /// </summary>
  /// <value>
  /// The e-mail address of the sender.
  /// </value>
  /// <remarks>
  /// <para>
  /// The e-mail address of the sender.
  /// </para>
  /// </remarks>
  public string? From { get; set; }

  /// <summary>
  /// Gets or sets the subject line of the e-mail message.
  /// </summary>
  /// <value>
  /// The subject line of the e-mail message.
  /// </value>
  /// <remarks>
  /// <para>
  /// The subject line of the e-mail message.
  /// </para>
  /// </remarks>
  public string? Subject { get; set; }

  /// <summary>
  /// Gets or sets the name of the SMTP relay mail server to use to send 
  /// the e-mail messages.
  /// </summary>
  /// <value>
  /// The name of the e-mail relay server. If SmtpServer is not set, the 
  /// name of the local SMTP server is used.
  /// </value>
  /// <remarks>
  /// <para>
  /// The name of the e-mail relay server. If SmtpServer is not set, the 
  /// name of the local SMTP server is used.
  /// </para>
  /// </remarks>
  public string? SmtpHost { get; set; }

  /// <summary>
  /// The mode to use to authentication with the SMTP server
  /// </summary>
  /// <remarks>
  /// <para>
  /// Valid Authentication mode values are: <see cref="SmtpAuthentication.None"/>, 
  /// <see cref="SmtpAuthentication.Basic"/>, and <see cref="SmtpAuthentication.Ntlm"/>. 
  /// The default value is <see cref="SmtpAuthentication.None"/>. When using 
  /// <see cref="SmtpAuthentication.Basic"/> you must specify the <see cref="Username"/> 
  /// and <see cref="Password"/> to use to authenticate.
  /// When using <see cref="SmtpAuthentication.Ntlm"/> the Windows credentials for the current
  /// thread, if impersonating, or the process will be used to authenticate. 
  /// </para>
  /// </remarks>
  public SmtpAuthentication Authentication { get; set; } = SmtpAuthentication.None;

  /// <summary>
  /// The username to use to authenticate with the SMTP server
  /// </summary>
  /// <remarks>
  /// <para>
  /// A <see cref="Username"/> and <see cref="Password"/> must be specified when 
  /// <see cref="Authentication"/> is set to <see cref="SmtpAuthentication.Basic"/>, 
  /// otherwise the username will be ignored. 
  /// </para>
  /// </remarks>
  public string? Username { get; set; }

  /// <summary>
  /// The password to use to authenticate with the SMTP server
  /// </summary>
  /// <remarks>
  /// <para>
  /// A <see cref="Username"/> and <see cref="Password"/> must be specified when 
  /// <see cref="Authentication"/> is set to <see cref="SmtpAuthentication.Basic"/>, 
  /// otherwise the password will be ignored. 
  /// </para>
  /// </remarks>
  public string? Password { get; set; }

  /// <summary>
  /// The port on which the SMTP server is listening
  /// </summary>
  /// <remarks>
  /// <para>
  /// The port on which the SMTP server is listening. The default
  /// port is <c>25</c>.
  /// </para>
  /// </remarks>
  public int Port { get; set; } = 25;

  /// <summary>
  /// Gets or sets the priority of the e-mail message
  /// </summary>
  /// <value>
  /// One of the <see cref="MailPriority"/> values.
  /// </value>
  /// <remarks>
  /// <para>
  /// Sets the priority of the e-mails generated by this
  /// appender. The default priority is <see cref="MailPriority.Normal"/>.
  /// </para>
  /// <para>
  /// If you are using this appender to report errors then
  /// you may want to set the priority to <see cref="MailPriority.High"/>.
  /// </para>
  /// </remarks>
  public MailPriority Priority { get; set; } = MailPriority.Normal;

  /// <summary>
  /// Enable or disable use of SSL when sending e-mail message
  /// </summary>
  /// <remarks>
  /// This is available on MS .NET 2.0 runtime and higher
  /// </remarks>
  public bool EnableSsl { get; set; }

  /// <summary>
  /// Gets or sets the reply-to e-mail address.
  /// </summary>
  public string? ReplyTo { get; set; }

  /// <summary>
  /// Gets or sets the subject encoding to be used.
  /// </summary>
  /// <remarks>
  /// The default encoding is the operating system's current ANSI codepage.
  /// </remarks>
  public Encoding SubjectEncoding { get; set; } = Encoding.UTF8;

  /// <summary>
  /// Gets or sets the body encoding to be used.
  /// </summary>
  /// <remarks>
  /// The default encoding is UTF-8.
  /// A character it cannot represent is written as a <c>\uXXXX</c> escape.
  /// </remarks>
  public Encoding BodyEncoding { get; set; } = Encoding.UTF8;

  /// <summary>
  /// Sends the contents of the cyclic buffer as an e-mail message.
  /// </summary>
  /// <param name="events">The logging events to send.</param>
  protected override void SendBuffer(LoggingEvent[] events)
  {
    events.EnsureNotNull();
    // Note: this code already owns the monitor for this
    // appender. This frees us from needing to synchronize again.
    List<string> bodies;
    try
    {
      bodies = RenderBodies(events);
    }
    catch (Exception e) when (!e.IsFatal())
    {
      ErrorHandler.Error($"Failed to create the mails for {events.Length} logging event(s).", e);
      return;
    }

    // Sent synchronously under the appender lock: a split batch waits SendTimeoutMillis per mail.
    foreach (string body in bodies)
    {
      try
      {
        SendEmail(body);
      }
      catch (Exception e) when (!e.IsFatal())
      {
        // Each mail on its own: one refused part does not cost the rest of the batch.
        ErrorHandler.Error("Error occurred while sending e-mail notification.", e);
      }
    }
  }

  /// <inheritdoc/>
  public override void ActivateOptions()
  {
    base.ActivateOptions();
    WarnIfNoRoomForRecords();
  }

  /// <summary>
  /// Gets or sets the largest mail body, in bytes of <see cref="BodyEncoding"/>, header and footer included.
  /// </summary>
  /// <value>At least 4096. Default 1048576.</value>
  /// <remarks>
  /// A server refuses an oversize mail as a whole, so a batch over the budget goes out as several mails
  /// and a record too long for one mail is cut and marked <c>...[truncated]</c>. Quoted-printable can
  /// triple the size on the wire.
  /// </remarks>
  /// <exception cref="ArgumentOutOfRangeException">The value specified is less than 4096.</exception>
  public int MaxBodySize
  {
    get;
    set
    {
      if (value < MailBodies.MinBodySize)
      {
        throw SystemInfo.CreateArgumentOutOfRangeException(value,
          $"The value specified is less than {MailBodies.MinBodySize}.");
      }
      field = value;
    }
  } = MailBodies.DefaultBodySize;

  /// <summary>
  /// Renders the batch into mail bodies that each fit <see cref="MaxBodySize"/>, and reports a cut.
  /// </summary>
  /// <param name="events">The logging events to send.</param>
  /// <returns>At least one body.</returns>
  private List<string> RenderBodies(LoggingEvent[] events)
  {
    string[] records = MailBodies.Render(events, RenderLoggingEvent, ErrorHandler);

    List<string> bodies = MailBodies.Split(Layout?.Header, records, Layout?.Footer,
      BodyEncoding.WithEscapingFallback(), MaxBodySize, out int cutRecords);
    if (cutRecords > 0)
    {
      ErrorHandler.Error($"Truncated {cutRecords} logging event(s) to fit a mail body of {MaxBodySize} bytes.");
    }
    return bodies;
  }

  /// <summary>
  /// Warns once when header and footer leave no room for record text in <see cref="MaxBodySize"/>.
  /// </summary>
  private void WarnIfNoRoomForRecords()
  {
    if (!MailBodies.LeavesRoomForRecords(Layout?.Header, Layout?.Footer, BodyEncoding.WithEscapingFallback(), MaxBodySize))
    {
      ErrorHandler.Error(
        $"Header and footer leave no room in a mail body of {MaxBodySize} bytes: every event will be sent as the truncation marker alone.");
    }
  }

  /// <summary>
  /// This appender requires a <see cref="Layout"/> to be set.
  /// </summary>
  protected override bool RequiresLayout => true;

  /// <summary>
  /// How long one send may take before it is abandoned. Defaults to 15000.
  /// </summary>
  /// <remarks>
  /// The mail goes out under the appender lock, and <see cref="System.Net.Mail.SmtpClient"/>
  /// waits 100 seconds by default. There is no "wait forever" value: 0 means "do not wait".
  /// </remarks>
  /// <exception cref="ArgumentOutOfRangeException">The value specified is not positive.</exception>
  public int SendTimeoutMillis
  {
    get => _sendTimeoutMillis;
    set
    {
      if (value <= 0)
      {
        throw SystemInfo.CreateArgumentOutOfRangeException(value,
          "The value specified for SendTimeoutMillis is not positive.");
      }
      _sendTimeoutMillis = value;
    }
  }

  /// <summary>
  /// Send the email message
  /// </summary>
  /// <param name="messageBody">the body text to include in the mail</param>
  protected virtual void SendEmail(string messageBody)
  {
    // Create and configure the smtp client
#pragma warning disable CS0618 // Type or member is obsolete
#if NET35
    SmtpClient smtpClient = new();
    // Only the 4.0 runtime and later can dispose the client.
    using IDisposable? disposable = smtpClient as IDisposable;
#else
    using SmtpClient smtpClient = new();
#endif
#pragma warning restore CS0618 // Type or member is obsolete
    if (!string.IsNullOrEmpty(SmtpHost))
    {
      smtpClient.Host = SmtpHost;
    }
    smtpClient.Port = Port;
    smtpClient.DeliveryMethod = SmtpDeliveryMethod.Network;
    smtpClient.EnableSsl = EnableSsl;
    smtpClient.Timeout = SendTimeoutMillis;

    if (Authentication == SmtpAuthentication.Basic)
    {
      // Perform basic authentication
      smtpClient.Credentials = new System.Net.NetworkCredential(Username, Password);
    }
    else if (Authentication == SmtpAuthentication.Ntlm)
    {
      // Perform integrated authentication (NTLM)
      smtpClient.Credentials = System.Net.CredentialCache.DefaultNetworkCredentials;
    }

    using MailMessage mailMessage = new();
    FillMailMessage(mailMessage, messageBody.EnsureNotNull());

    // TODO: Consider using SendAsync to send the message without blocking. We would need a SendCompletedCallback to log errors.
    smtpClient.Send(mailMessage);
  }

  private void FillMailMessage(MailMessage mailMessage, string messageBody)
  {
    mailMessage.Body = messageBody.EscapeUnencodableText(BodyEncoding);
    mailMessage.BodyEncoding = BodyEncoding;
    mailMessage.From = new MailAddress(From.EnsureNotNull());
    mailMessage.To.Add(_to.EnsureNotNull());
    if (!string.IsNullOrEmpty(_cc))
    {
      mailMessage.CC.Add(_cc);
    }
    if (!string.IsNullOrEmpty(_bcc))
    {
      mailMessage.Bcc.Add(_bcc);
    }
    if (!string.IsNullOrEmpty(ReplyTo))
    {
#if NET35
      mailMessage.ReplyTo = new MailAddress(ReplyTo);
#else
      mailMessage.ReplyToList.Add(new MailAddress(ReplyTo));
#endif
    }
    mailMessage.Subject = Subject;
    mailMessage.SubjectEncoding = SubjectEncoding;
    mailMessage.Priority = Priority;
  }

  private int _sendTimeoutMillis = 15_000;
  private string? _to;
  private string? _cc;
  private string? _bcc;

  // authentication fields

  // server port, default port 25

  /// <summary>
  /// Values for the <see cref="Authentication"/> property.
  /// </summary>
  /// <remarks>
  /// <para>
  /// SMTP authentication modes.
  /// </para>
  /// </remarks>
  public enum SmtpAuthentication
  {
    /// <summary>
    /// No authentication
    /// </summary>
    None,

    /// <summary>
    /// Basic authentication.
    /// </summary>
    /// <remarks>
    /// Requires a username and password to be supplied
    /// </remarks>
    Basic,

    /// <summary>
    /// Integrated authentication
    /// </summary>
    /// <remarks>
    /// Uses the Windows credentials from the current thread or process to authenticate.
    /// </remarks>
    Ntlm
  }

  // Allow semicolon delimiters for backward compatibility.
  private static readonly char[] _addressDelimiters = [',', ';'];

  /// <summary>
  /// Trims leading and trailing commas or semicolons
  /// </summary>
  private static string? MaybeTrimSeparators(string? s) => s?.Trim(_addressDelimiters);
}