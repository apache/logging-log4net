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
using System.IO;

using System.Text;
using log4net.Appender.Internal;
using log4net.Core;
using log4net.Util;

namespace log4net.Appender;

/// <summary>
/// Send an email when a specific logging event occurs, typically on errors 
/// or fatal errors. Rather than sending via smtp it writes a file into the
/// directory specified by <see cref="PickupDir"/>. This allows services such
/// as the IIS SMTP agent to manage sending the messages.
/// </summary>
/// <remarks>
/// <para>
/// The configuration for this appender is identical to that of the <c>SMTPAppender</c>,
/// except that instead of specifying the <c>SMTPAppender.SMTPHost</c> you specify
/// <see cref="PickupDir"/>.
/// </para>
/// <para>
/// The number of logging events delivered in this e-mail depend on
/// the value of <see cref="BufferingAppenderSkeleton.BufferSize"/> option. The
/// <see cref="SmtpPickupDirAppender"/> keeps only the last
/// <see cref="BufferingAppenderSkeleton.BufferSize"/> logging events in its 
/// cyclic buffer. This keeps memory requirements at a reasonable level while 
/// still delivering useful application context.
/// </para>
/// </remarks>
/// <author>Niall Daley</author>
/// <author>Nicko Cadell</author>
public class SmtpPickupDirAppender : BufferingAppenderSkeleton
{
  /// <summary>
  /// Gets or sets a semicolon-delimited list of recipient e-mail addresses.
  /// </summary>
  public string? To { get; set; }

  /// <summary>
  /// Gets or sets the e-mail address of the sender.
  /// </summary>
  public string? From { get; set; }

  /// <summary>
  /// Gets or sets the subject line of the e-mail message.
  /// </summary>
  public string? Subject { get; set; }

  /// <summary>
  /// Gets or sets the path to write the messages to.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Gets or sets the path to write the messages to. This should be the same
  /// as that used by the agent sending the messages.
  /// </para>
  /// </remarks>
  public string? PickupDir { get; set; }

  /// <summary>
  /// Gets or sets the file extension for the generated files
  /// </summary>
  public string? FileExtension
  {
    get => _fileExtension;
    set
    {
      _fileExtension = value ?? string.Empty;
      // Make sure any non-empty extension starts with a dot
      if (!string.IsNullOrEmpty(_fileExtension) && !_fileExtension.StartsWith(".", StringComparison.Ordinal))
      {
        _fileExtension = "." + _fileExtension;
      }
    }
  }

  /// <summary>
  /// Gets or sets the <see cref="SecurityContext"/> used to write to the pickup directory.
  /// </summary>
  /// <value>
  /// The <see cref="SecurityContext"/> used to write to the pickup directory.
  /// </value>
  /// <remarks>
  /// <para>
  /// Unless a <see cref="SecurityContext"/> specified here for this appender
  /// the <see cref="SecurityContextProvider.DefaultProvider"/> is queried for the
  /// security context to use. The default behavior is to use the security context
  /// of the current thread.
  /// </para>
  /// </remarks>
  public SecurityContext? SecurityContext { get; set; }

  /// <summary>
  /// Gets or sets the largest mail body, in UTF-8 bytes, header and footer included.
  /// </summary>
  /// <value>At least 4096. Default 1048576.</value>
  /// <remarks>
  /// A server refuses an oversize mail as a whole, so a batch over the budget is written as several
  /// files and a record too long for one mail is cut and marked <c>...[truncated]</c>.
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
  /// Sends the contents of the cyclic buffer as an e-mail message.
  /// </summary>
  /// <param name="events">The logging events to send.</param>
  /// <remarks>
  /// <para>
  /// Sends the contents of the cyclic buffer as an e-mail message.
  /// </para>
  /// </remarks>
  protected override void SendBuffer(LoggingEvent[] events)
  {
    events.EnsureNotNull();
    // Note: this code already owns the monitor for this
    // appender. This frees us from needing to synchronize again.
    try
    {
      string[] records = MailBodies.Render(events, RenderLoggingEvent, ErrorHandler);
      for (int i = 0; i < records.Length; i++)
      {
        // A CR without LF from content would get the mail refused by a strict MTA.
        records[i] = records[i].EscapeLoneCarriageReturns().EscapeNulCharacters();
      }

      // No SMTP DATA terminator: the pickup service reads the file to its end.
      List<string> bodies = MailBodies.Split(Layout?.Header, records, Layout?.Footer + Environment.NewLine,
        Encoding.UTF8, MaxBodySize, out int cutRecords);
      if (cutRecords > 0)
      {
        ErrorHandler.Error($"Truncated {cutRecords} logging event(s) to fit a mail body of {MaxBodySize} bytes.");
      }

      foreach (string body in bodies)
      {
        try
        {
          WriteMail(body);
        }
        catch (Exception e) when (!e.IsFatal())
        {
          // Each mail on its own: one failed file does not cost the rest of the batch.
          ErrorHandler.Error($"Failed to write a mail to the pickup directory [{PickupDir}].", e);
        }
      }
    }
    catch (Exception e) when (!e.IsFatal())
    {
      ErrorHandler.Error($"Failed to create the mails for {events.Length} logging event(s).", e);
    }
  }

  /// <summary>
  /// Writes one mail file into <see cref="PickupDir"/>.
  /// </summary>
  private void WriteMail(string text)
  {
    // Decided before the file is opened: the transfer encoding depends on the whole body.
    bool eightBit = MailBodies.FitsEightBit(text);

    StreamWriter writer;

    // Impersonate to open the file
    // Written under its final name: an I/O error mid write leaves a partial mail, accepted.
    string filePath = Path.Combine(PickupDir.EnsureNotNull(), Guid.NewGuid().ToString("N") + _fileExtension);
    using (SecurityContext?.Impersonate(this))
    {
      // Not File.CreateText: its encoding throws on an unpaired surrogate and would leave a truncated mail.
      writer = new StreamWriter(filePath, false, new UTF8Encoding(false));
    }

    using (writer)
    {
      writer.WriteLine("To: " + To);
      writer.WriteLine("From: " + From);
      writer.WriteLine("Subject: " + Subject);
      writer.WriteLine("Date: " + DateTime.UtcNow.ToString("r"));
      writer.WriteLine("MIME-Version: 1.0");
      writer.WriteLine("Content-Type: text/plain; charset=utf-8");
      writer.WriteLine("Content-Transfer-Encoding: " + (eightBit ? "8bit" : "base64"));
      writer.WriteLine();

      if (eightBit)
      {
        writer.Write(text);
      }
      else
      {
        WriteBase64(writer, text);
      }
    }
  }

  /// <summary>
  /// Activate the options on this appender. 
  /// </summary>
  /// <remarks>
  /// <para>
  /// This is part of the <see cref="IOptionHandler"/> delayed object
  /// activation scheme. The <see cref="ActivateOptions"/> method must 
  /// be called on this object after the configuration properties have
  /// been set. Until <see cref="ActivateOptions"/> is called this
  /// object is in an undefined state and must not be used. 
  /// </para>
  /// <para>
  /// If any of the configuration properties are modified then 
  /// <see cref="ActivateOptions"/> must be called again.
  /// </para>
  /// </remarks>
  public override void ActivateOptions()
  {
    if (PickupDir is null)
    {
      throw new ArgumentException($"{nameof(PickupDir)} must be specified", nameof(PickupDir));
    }

    SecurityContext ??= SecurityContextProvider.DefaultProvider.CreateSecurityContext(this);

    using (SecurityContext.Impersonate(this))
    {
      PickupDir = ConvertToFullPath(PickupDir.Trim());
    }

    // After the path: a resize in the base sends the old buffer into PickupDir.
    base.ActivateOptions();
    if (!MailBodies.LeavesRoomForRecords(Layout?.Header, Layout?.Footer + Environment.NewLine, Encoding.UTF8, MaxBodySize))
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
  /// Convert a path into a fully qualified path.
  /// </summary>
  /// <param name="path">The path to convert.</param>
  /// <returns>The fully qualified path.</returns>
  /// <remarks>
  /// <para>
  /// Converts the path specified to a fully
  /// qualified path. If the path is relative it is
  /// taken as relative from the application base 
  /// directory.
  /// </para>
  /// </remarks>
  protected static string ConvertToFullPath(string path) => SystemInfo.ConvertToFullPath(path);

  private string _fileExtension = string.Empty;

  /// <summary>
  /// Writes the UTF-8 octets of <paramref name="text"/> as base64 lines of 76 characters (RFC 2045 6.8).
  /// </summary>
  private static void WriteBase64(TextWriter writer, string text)
  {
    // Not Base64FormattingOptions.InsertLineBreaks: it hardcodes CR LF, the file uses Environment.NewLine.
    const int octetsPerLine = 57;
    byte[] octets = Encoding.UTF8.GetBytes(text);
    for (int offset = 0; offset < octets.Length; offset += octetsPerLine)
    {
      writer.WriteLine(Convert.ToBase64String(octets, offset, Math.Min(octetsPerLine, octets.Length - offset)));
    }
  }
}