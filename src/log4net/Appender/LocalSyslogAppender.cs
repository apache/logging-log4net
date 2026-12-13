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
using System.Runtime.InteropServices;
using System.Text;

using log4net.Appender.Internal;
using log4net.Core;
using log4net.Util;

namespace log4net.Appender;

/// <summary>
/// Logs events to a local syslog service.
/// </summary>
/// <remarks>
/// <note>
/// This appender uses the POSIX libc library functions <c>openlog</c>, <c>syslog</c>, and <c>closelog</c>.
/// If these functions are not available on the local system then this appender will not work!
/// </note>
/// <para>
/// The functions <c>openlog</c>, <c>syslog</c>, and <c>closelog</c> are specified in SUSv2 and 
/// POSIX 1003.1-2001 standards. These are used to log messages to the local syslog service.
/// </para>
/// <para>
/// This appender talks to a local syslog service. If you need to log to a remote syslog
/// daemon and you cannot configure your local syslog service to do this you may be
/// able to use the <see cref="RemoteSyslogAppender"/> to log via UDP.
/// </para>
/// <para>
/// Syslog messages must have a facility and and a severity. The severity
/// is derived from the Level of the logging event.
/// The facility must be chosen from the set of defined syslog 
/// <see cref="SyslogFacility"/> values. The facilities list is predefined
/// and cannot be extended.
/// </para>
/// <para>
/// An identifier is specified with each log message. This can be specified
/// by setting the <see cref="Identity"/> property. The identity (also know 
/// as the tag) must not contain white space. The default value for the
/// identity is the application name (from <see cref="SystemInfo.ApplicationFriendlyName"/>).
/// </para>
/// </remarks>
/// <author>Rob Lyon</author>
/// <author>Nicko Cadell</author>
public class LocalSyslogAppender : AppenderSkeleton
{
  /// <summary>
  /// syslog severities
  /// </summary>
  /// <remarks>
  /// <para>
  /// The log4net Level maps to a syslog severity using the
  /// <see cref="AddMapping"/> method and the <see cref="LevelSeverity"/>
  /// class. The severity is set on <see cref="LevelSeverity.Severity"/>.
  /// </para>
  /// </remarks>
  public enum SyslogSeverity
  {
    /// <summary>
    /// system is unusable
    /// </summary>
    Emergency = 0,

    /// <summary>
    /// action must be taken immediately
    /// </summary>
    Alert = 1,

    /// <summary>
    /// critical conditions
    /// </summary>
    Critical = 2,

    /// <summary>
    /// error conditions
    /// </summary>
    Error = 3,

    /// <summary>
    /// warning conditions
    /// </summary>
    Warning = 4,

    /// <summary>
    /// normal but significant condition
    /// </summary>
    Notice = 5,

    /// <summary>
    /// informational
    /// </summary>
    Informational = 6,

    /// <summary>
    /// debug-level messages
    /// </summary>
    Debug = 7
  };

  /// <summary>
  /// syslog facilities
  /// </summary>
  /// <remarks>
  /// <para>
  /// The syslog facility defines which subsystem the logging comes from.
  /// This is set on the <see cref="Facility"/> property.
  /// </para>
  /// </remarks>
  public enum SyslogFacility
  {
    /// <summary>
    /// kernel messages
    /// </summary>
    Kernel = 0,

    /// <summary>
    /// random user-level messages
    /// </summary>
    User = 1,

    /// <summary>
    /// mail system
    /// </summary>
    Mail = 2,

    /// <summary>
    /// system daemons
    /// </summary>
    Daemons = 3,

    /// <summary>
    /// security/authorization messages
    /// </summary>
    Authorization = 4,

    /// <summary>
    /// messages generated internally by syslogd
    /// </summary>
    Syslog = 5,

    /// <summary>
    /// line printer subsystem
    /// </summary>
    Printer = 6,

    /// <summary>
    /// network news subsystem
    /// </summary>
    News = 7,

    /// <summary>
    /// UUCP subsystem
    /// </summary>
    Uucp = 8,

    /// <summary>
    /// clock (cron/at) daemon
    /// </summary>
    Clock = 9,

    /// <summary>
    /// security/authorization  messages (private)
    /// </summary>
    Authorization2 = 10,

    /// <summary>
    /// ftp daemon
    /// </summary>
    Ftp = 11,

    /// <summary>
    /// NTP subsystem
    /// </summary>
    Ntp = 12,

    /// <summary>
    /// log audit
    /// </summary>
    Audit = 13,

    /// <summary>
    /// log alert
    /// </summary>
    Alert = 14,

    /// <summary>
    /// clock daemon
    /// </summary>
    Clock2 = 15,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local0 = 16,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local1 = 17,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local2 = 18,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local3 = 19,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local4 = 20,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local5 = 21,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local6 = 22,

    /// <summary>
    /// reserved for local use
    /// </summary>
    Local7 = 23
  }

  /// <summary>
  /// Message identity
  /// </summary>
  /// <remarks>
  /// <para>
  /// An identifier is specified with each log message. This can be specified
  /// by setting the <see cref="Identity"/> property. The identity (also known 
  /// as the tag) must not contain white space. The default value for the
  /// identity is the application name (from <see cref="SystemInfo.ApplicationFriendlyName"/>).
  /// </para>
  /// </remarks>
  public string? Identity { get; set; }

  /// <summary>
  /// Syslog facility
  /// </summary>
  /// <remarks>
  /// Set to one of the <see cref="SyslogFacility"/> values. The list of
  /// facilities is predefined and cannot be extended. The default value
  /// is <see cref="SyslogFacility.User"/>.
  /// </remarks>
  public SyslogFacility Facility { get; set; } = SyslogFacility.User;

  /// <summary>
  /// Add a mapping of level to severity
  /// </summary>
  /// <param name="mapping">The mapping to add</param>
  /// <remarks>
  /// <para>
  /// Adds a <see cref="LevelSeverity"/> to this appender.
  /// </para>
  /// </remarks>
  public void AddMapping(LevelSeverity mapping) => _levelMapping.Add(mapping);

  /// <summary>
  /// Initialize the appender based on the options set.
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
  [System.Security.SecuritySafeCritical]
  public override void ActivateOptions()
  {
    base.ActivateOptions();
    if (NewLineHandling is not (SyslogNewLineHandling.Escape or SyslogNewLineHandling.Keep or SyslogNewLineHandling.Split))
    {
      throw SystemInfo.CreateArgumentOutOfRangeException(NewLineHandling,
        $"The NewLineHandling is not {SyslogNewLineHandling.Escape} or {SyslogNewLineHandling.Keep} or {SyslogNewLineHandling.Split}.");
    }

    _levelMapping.ActivateOptions();

    // Set to app name by default
    string? identString = Identity ?? SystemInfo.ApplicationFriendlyName;

    // create the native heap ansi string. Note this is a copy of our string
    // so we do not need to hold on to the string itself, holding on to the
    // handle will keep the heap ansi string alive.
    IntPtr identity = Marshal.StringToHGlobalAnsi(identString);

    lock (_syslogSyncRoot)
    {
      IntPtr replaced = _handleToIdentity;
      try
      {
        // open syslog
        NativeMethods.openlog(identity, 1, Facility);
      }
      catch
      {
        Marshal.FreeHGlobal(identity);
        throw;
      }

      _handleToIdentity = identity;

      // Only now that openlog points at the new string. Freeing it before would leave libc
      // dereferencing it for every record, and not freeing it at all leaked one buffer per call,
      // which ActivateOptions may be called repeatedly.
      if (replaced != IntPtr.Zero)
      {
        Marshal.FreeHGlobal(replaced);
      }
    }
  }

  /// <summary>
  /// This method is called by the <see cref="AppenderSkeleton.DoAppend(LoggingEvent)"/> method.
  /// </summary>
  /// <param name="loggingEvent">The event to log.</param>
  /// <remarks>
  /// <para>
  /// Writes the event to a remote syslog daemon.
  /// </para>
  /// <para>
  /// The format of the output will depend on the appender's layout.
  /// </para>
  /// </remarks>
  [System.Security.SecuritySafeCritical]
  [System.Security.Permissions.SecurityPermission(System.Security.Permissions.SecurityAction.Demand, UnmanagedCode = true)]
  protected override void Append(LoggingEvent loggingEvent)
  {
    int priority = GeneratePriority(Facility, GetSeverity(loggingEvent.EnsureNotNull().Level));
    foreach (string record in GetRecords(RenderLoggingEvent(loggingEvent).EscapeNulCharacters()))
    {
      // glibc folds %% back, so the record is cut before the doubling: the socket carries the cut text.
      NativeMethods.syslog(priority, EscapePercent(record));
    }
  }

  /// <summary>
  /// Turns a rendered event into the records to send: newlines handled as configured, each record
  /// cut to <see cref="MaxRecordSize"/> and the cut reported.
  /// </summary>
  /// <param name="message">The rendered event, NUL already escaped.</param>
  /// <returns>The records, before <see cref="EscapePercent"/>.</returns>
  private string[] GetRecords(string message)
  {
    string[] records = NewLineHandling switch
    {
      // Empty lines are dropped on purpose, see .oss-scanner/threat_model.md.
      SyslogNewLineHandling.Split => Array.ConvertAll(SplitLines(message), line => line.EscapeOtherLineBreaks()),
      SyslogNewLineHandling.Keep => [message],
      // Escape, also for undefined values.
      _ => [EscapeNewLines(message).EscapeOtherLineBreaks()]
    };

    for (int i = 0; i < records.Length; i++)
    {
      int length = Encoding.UTF8.GetByteCount(records[i]);
      if (length > MaxRecordSize)
      {
        records[i] = records[i].TruncateToBytes(Encoding.UTF8, MaxRecordSize, out int cut);
        ErrorHandler.Error($"Truncated a syslog record from {length} to {cut} bytes.");
      }
    }

    return records;
  }

  /// <summary>
  /// Gets or sets the largest record this appender passes to <c>syslog(3)</c>, in UTF-8 bytes.
  /// </summary>
  /// <value>At least 512. Default 204800.</value>
  /// <remarks>
  /// glibc drops a record larger than the socket send buffer (212960 bytes with the default
  /// <c>net.core.wmem_default</c>) without a word, and the default leaves room for its prefix. A longer
  /// record is cut, marked <c>...[truncated]</c> and reported, per line in <see cref="SyslogNewLineHandling.Split"/> mode.
  /// The musl C library cuts a record at 1024 bytes: set 957 there.
  /// </remarks>
  /// <exception cref="ArgumentOutOfRangeException">The value specified is less than 512.</exception>
  public int MaxRecordSize
  {
    get;
    set
    {
      if (value < MinRecordSize)
      {
        throw SystemInfo.CreateArgumentOutOfRangeException(value,
          $"The value specified is less than {MinRecordSize}.");
      }
      field = value;
    }
  } = 204800;

  private const int MinRecordSize = 512;

  /// <summary>
  /// Doubles every <c>%</c>, so that the record libc takes as a printf format string renders as
  /// the text the layout produced.
  /// </summary>
  /// <param name="message">The rendered message.</param>
  /// <returns>The message with every percent sign escaped.</returns>
  private static string EscapePercent(string message)
    => message.IndexOf('%') < 0 ? message : message.Replace("%", "%%");

  /// <summary>
  /// What to do with the newlines in logged content. Defaults to
  /// <see cref="SyslogNewLineHandling.Escape"/>.
  /// </summary>
  /// <remarks>
  /// A newline in content ends the record for daemons that write the message through to a line
  /// oriented log, letting content forge a second, authentic looking entry.
  /// </remarks>
  public SyslogNewLineHandling NewLineHandling { get; set; }
    = SyslogNewLineHandling.Escape;

  /// <summary>
  /// Replaces the newlines with a visible <c>\r</c> or <c>\n</c> escape.
  /// </summary>
  /// <param name="message">The rendered message.</param>
  /// <returns>The message with every newline escaped.</returns>
  private static string EscapeNewLines(string message)
    => message.IndexOf('\r') < 0 && message.IndexOf('\n') < 0
      ? message
      : message.Replace("\r", "\\r").Replace("\n", "\\n");

  /// <summary>
  /// Splits the message into the lines to send as separate records, dropping the empty ones.
  /// </summary>
  /// <param name="message">The rendered message.</param>
  /// <returns>One entry per non-empty line.</returns>
  private static string[] SplitLines(string message)
    => message.Split(_newLines, StringSplitOptions.RemoveEmptyEntries);

  private static readonly string[] _newLines = ["\r\n", "\n", "\r"];

  /// <summary>
  /// Close the syslog when the appender is closed
  /// </summary>
  /// <remarks>
  /// <para>
  /// <c>closelog</c> applies to the process rather than to this instance, so closing one appender
  /// ends the syslog connection for every other instance as well. A later record reopens it.
  /// </para>
  /// </remarks>
  [System.Security.SecuritySafeCritical]
  protected override void OnClose()
  {
    base.OnClose();

    try
    {
      // close syslog
      NativeMethods.closelog();
    }
    catch (DllNotFoundException)
    {
      // Ignore dll not found at this point
    }

    // The identity is deliberately not freed. openlog registered it for the whole process, so it
    // outlives this appender: another instance may still be logging through it. ActivateOptions
    // replaces it rather than letting them accumulate.
  }

  /// <summary>
  /// This appender requires a <see cref="AppenderSkeleton.Layout"/> to be set.
  /// </summary>
  protected override bool RequiresLayout => true;

  /// <summary>
  /// Translates a log4net level to a syslog severity.
  /// </summary>
  /// <param name="level">A log4net level.</param>
  /// <returns>A syslog severity.</returns>
  protected virtual SyslogSeverity GetSeverity(Level? level)
  {
    if (_levelMapping.Lookup(level) is LevelSeverity levelSeverity)
    {
      return levelSeverity.Severity;
    }

    //
    // Fall back to sensible default values
    //

    if (level is null)
    {
      // Default setting
      return SyslogSeverity.Debug;
    }
    if (level >= Level.Alert)
    {
      return SyslogSeverity.Alert;
    }
    else if (level >= Level.Critical)
    {
      return SyslogSeverity.Critical;
    }
    else if (level >= Level.Error)
    {
      return SyslogSeverity.Error;
    }
    else if (level >= Level.Warn)
    {
      return SyslogSeverity.Warning;
    }
    else if (level >= Level.Notice)
    {
      return SyslogSeverity.Notice;
    }
    else if (level >= Level.Info)
    {
      return SyslogSeverity.Informational;
    }
    // Default setting
    return SyslogSeverity.Debug;
  }

  /// <summary>
  /// Generate a syslog priority.
  /// </summary>
  /// <param name="facility">The syslog facility.</param>
  /// <param name="severity">The syslog severity.</param>
  /// <returns>A syslog priority.</returns>
  private static int GeneratePriority(SyslogFacility facility, SyslogSeverity severity)
    => ((int)facility * 8) + (int)severity;

  /// <summary>
  /// Marshaled handle to the identity string currently registered with <c>openlog</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// We have to hold on to the string as the <c>openlog</c> and <c>syslog</c> APIs just hold the
  /// pointer to the ident and dereference it for each log message.
  /// </para>
  /// <para>
  /// The registration belongs to the process rather than to an instance, so this is static: a
  /// second appender replaces the identity of the first instead of adding one.
  /// </para>
  /// </remarks>
  private static IntPtr _handleToIdentity = IntPtr.Zero;

  /// <summary>
  /// Guards <see cref="_handleToIdentity"/> against two appenders being activated at once.
  /// </summary>
  private static readonly object _syslogSyncRoot = new();

  /// <summary>
  /// Mapping from level object to syslog severity
  /// </summary>
  private readonly LevelMapping _levelMapping = new();

  /// <summary>
  /// A class to act as a mapping between the level that a logging call is made at and
  /// the syslog severity that is should be logged at.
  /// </summary>
  public class LevelSeverity : LevelMappingEntry
  {
    /// <summary>
    /// The mapped syslog severity for the specified level
    /// </summary>
    public SyslogSeverity Severity { get; set; }
  }
}