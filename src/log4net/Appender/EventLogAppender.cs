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

// netstandard doesn't support EventLog
#if NET462_OR_GREATER
using System;
using System.Diagnostics;
using System.Text;

using log4net.Util;
using log4net.Appender.Internal;
using log4net.Core;

namespace log4net.Appender;

/// <summary>
/// Writes events to the system event log.
/// </summary>
/// <remarks>
/// <para>
/// The appender will fail if you try to write using an event source that doesn't exist unless it is running with local administrator privileges.
/// See also http://logging.apache.org/log4net/release/faq.html#trouble-EventLog
/// </para>
/// <para>
/// The <c>EventID</c> of the event log entry can be
/// set using the <c>EventID</c> property (<see cref="LoggingEvent.Properties"/>)
/// on the <see cref="LoggingEvent"/>.
/// </para>
/// <para>
/// The <see cref="Category"/> of the event log entry can be
/// set using the <see cref="Category"/> property (<see cref="LoggingEvent.Properties"/>)
/// on the <see cref="LoggingEvent"/>.
/// </para>
/// <para>
/// The event log limits the size of a record. A message over about 30,700 characters is cut, marked
/// <c>...[truncated]</c> and reported.
/// </para>
/// <para>
/// When configuring the EventLogAppender a mapping can be
/// specified to map a logging level to an event log entry type. For example:
/// </para>
/// <code language="xml">
/// &lt;mapping&gt;
///   &lt;level value="ERROR" /&gt;
///   &lt;eventLogEntryType value="Error" /&gt;
/// &lt;/mapping&gt;
/// &lt;mapping&gt;
///   &lt;level value="DEBUG" /&gt;
///   &lt;eventLogEntryType value="Information" /&gt;
/// &lt;/mapping&gt;
/// </code>
/// <para>
/// The Level is the standard log4net logging level and eventLogEntryType can be any value
/// from the <see cref="EventLogEntryType"/> enum, i.e.:
/// <list type="bullet">
/// <item><term>Error</term><description>an error event</description></item>
/// <item><term>Warning</term><description>a warning event</description></item>
/// <item><term>Information</term><description>an informational event</description></item>
/// </list>
/// </para>
/// </remarks>
/// <author>Aspi Havewala</author>
/// <author>Douglas de la Torre</author>
/// <author>Nicko Cadell</author>
/// <author>Gert Driesen</author>
/// <author>Thomas Voss</author>
public class EventLogAppender : AppenderSkeleton
{
  /// <summary>
  /// Initializes a new instance of the <see cref="EventLogAppender" /> class.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Default constructor.
  /// </para>
  /// </remarks>
  public EventLogAppender()
  {
    ApplicationName = System.Threading.Thread.GetDomain().FriendlyName;
    LogName = "Application";  // Defaults to application log
    MachineName = ".";  // Only log on the local machine
  }

  /// <summary>
  /// The name of the log where messages will be stored.
  /// </summary>
  /// <value>
  /// The string name of the log where messages will be stored.
  /// </value>
  /// <remarks>
  /// <para>This is the name of the log as it appears in the Event Viewer
  /// tree. The default value is to log into the <c>Application</c>
  /// log, this is where most applications write their events. However
  /// if you need a separate log for your application (or applications)
  /// then you should set the <see cref="LogName"/> appropriately.</para>
  /// <para>This should not be used to distinguish your event log messages
  /// from those of other applications, the <see cref="ApplicationName"/>
  /// property should be used to distinguish events. This property should be 
  /// used to group together events into a single log.
  /// </para>
  /// </remarks>
  public string LogName { get; set; }

  /// <summary>
  /// Property used to set the Application name.  This appears in the
  /// event logs when logging.
  /// </summary>
  /// <value>
  /// The string used to distinguish events from different sources.
  /// </value>
  /// <remarks>
  /// Sets the event log source property.
  /// </remarks>
  public string ApplicationName { get; set; }

  /// <summary>
  /// This property is used to return the name of the computer to use
  /// when accessing the event logs.  Currently, this is the current
  /// computer, denoted by a dot "."
  /// </summary>
  /// <value>
  /// The string name of the machine holding the event log that 
  /// will be logged into.
  /// </value>
  /// <remarks>
  /// This property cannot be changed. It is currently set to '.'
  /// i.e. the local machine. This may be changed in future.
  /// </remarks>
  public string MachineName { get; }

  /// <summary>
  /// Add a mapping of level to <see cref="EventLogEntryType"/> - done by the config file
  /// </summary>
  /// <param name="mapping">The mapping to add</param>
  /// <remarks>
  /// <para>
  /// Add a <see cref="Level2EventLogEntryType"/> mapping to this appender.
  /// Each mapping defines the event log entry type for a level.
  /// </para>
  /// </remarks>
  public void AddMapping(Level2EventLogEntryType mapping) => _levelMapping.Add(mapping);

  /// <summary>
  /// Gets or sets the <see cref="SecurityContext"/> used to write to the EventLog.
  /// </summary>
  /// <value>
  /// The <see cref="SecurityContext"/> used to write to the EventLog.
  /// </value>
  /// <remarks>
  /// <para>
  /// The system security context used to write to the EventLog.
  /// </para>
  /// <para>
  /// Unless a <see cref="SecurityContext"/> specified here for this appender
  /// the <see cref="SecurityContextProvider.DefaultProvider"/> is queried for the
  /// security context to use. The default behavior is to use the security context
  /// of the current thread.
  /// </para>
  /// </remarks>
  public SecurityContext? SecurityContext { get; set; }

  /// <summary>
  /// Gets or sets the <see cref="EventId"/> to use unless one is explicitly specified via the <c>LoggingEvent</c>'s properties.
  /// </summary>
  /// <remarks>
  /// <para>
  /// The <c>EventID</c> of the event log entry will normally be
  /// set using the <c>EventID</c> property (<see cref="LoggingEvent.Properties"/>)
  /// on the <see cref="LoggingEvent"/>.
  /// This property provides the fallback value which defaults to 0. The event log accepts 0 to 65535.
  /// </para>
  /// </remarks>
  public int EventId { get; set; }


  /// <summary>
  /// Gets or sets the <see cref="Category"/> to use unless one is explicitly specified via the <c>LoggingEvent</c>'s properties.
  /// </summary>
  /// <remarks>
  /// <para>
  /// The <see cref="Category"/> of the event log entry will normally be
  /// set using the <see cref="Category"/> property (<see cref="LoggingEvent.Properties"/>)
  /// on the <see cref="LoggingEvent"/>.
  /// This property provides the fallback value which defaults to 0.
  /// </para>
  /// </remarks>
  public short Category { get; set; }

  /// <summary>
  /// Initialize the appender based on the options set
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
    try
    {
      base.ActivateOptions();

      SecurityContext ??= SecurityContextProvider.DefaultProvider.CreateSecurityContext(this);

      bool sourceAlreadyExists;
      string? currentLogName = null;

      using (SecurityContext.Impersonate(this))
      {
        sourceAlreadyExists = EventLog.SourceExists(ApplicationName);
        if (sourceAlreadyExists)
        {
          currentLogName = EventLog.LogNameFromSourceName(ApplicationName, MachineName);
        }
      }

      if (sourceAlreadyExists && currentLogName != LogName)
      {
        LogLog.Debug(_declaringType, $"Changing event source [{ApplicationName}] from log [{currentLogName}] to log [{LogName}]");
      }
      else if (!sourceAlreadyExists)
      {
        LogLog.Debug(_declaringType, $"Creating event source Source [{ApplicationName}] in log {LogName}]");
      }

      string? registeredLogName = null;

      using (SecurityContext.Impersonate(this))
      {
        if (sourceAlreadyExists && currentLogName != LogName)
        {
          //
          // Re-register this to the current application if the user has changed
          // the application / logfile association
          //
          EventLog.DeleteEventSource(ApplicationName, MachineName);
          CreateEventSource(ApplicationName, LogName, MachineName);

          registeredLogName = EventLog.LogNameFromSourceName(ApplicationName, MachineName);
        }
        else if (!sourceAlreadyExists)
        {
          CreateEventSource(ApplicationName, LogName, MachineName);

          registeredLogName = EventLog.LogNameFromSourceName(ApplicationName, MachineName);
        }
      }

      _levelMapping.ActivateOptions();

      LogLog.Debug(_declaringType, $"Source [{ApplicationName}] is registered to log [{registeredLogName}]");
    }
    catch (System.Security.SecurityException ex)
    {
      ErrorHandler.Error($"Caught a SecurityException trying to access the EventLog.  Most likely the event source {ApplicationName}"
          + " doesn't exist and must be created by a local administrator.  Will disable EventLogAppender."
          + "  See http://logging.apache.org/log4net/release/faq.html#trouble-EventLog",
          ex);
      Threshold = Level.Off;
    }
  }

  /// <summary>
  /// Create an event log source
  /// </summary>
  private static void CreateEventSource(string source, string logName, string machineName)
  {
    EventSourceCreationData eventSourceCreationData = new(source, logName)
    {
      MachineName = machineName
    };
    EventLog.CreateEventSource(eventSourceCreationData);
  }

  /// <summary>
  /// This method is called by the <see cref="AppenderSkeleton.DoAppend(LoggingEvent)"/>
  /// method. 
  /// </summary>
  /// <param name="loggingEvent">the event to log</param>
  /// <remarks>
  /// <para>Writes the event to the system event log using the 
  /// <see cref="ApplicationName"/>.</para>
  /// 
  /// <para>If the event has an <c>EventID</c> property (see <see cref="LoggingEvent.Properties"/>)
  /// set then this integer will be used as the event log event id. A value that is not a number from
  /// 0 to 65535 is reported, and <see cref="EventId"/> is used. An empty text is not reported.</para>
  /// 
  /// <para>
  /// A message over the limit of the event log is cut, marked <c>...[truncated]</c> and reported.
  /// </para>
  /// </remarks>
  protected override void Append(LoggingEvent loggingEvent)
  {
    //
    // Write the resulting string to the event log system
    //
    int eventId = GetEventId(loggingEvent.EnsureNotNull());

    short category = Category;
    // Look for the Category property
    if (loggingEvent.LookupProperty("Category") is object categoryPropertyObj)
    {
      if (categoryPropertyObj is short shortValue)
      {
        category = shortValue;
      }
      else
      {
        if (categoryPropertyObj is not string categoryPropertyString)
        {
          categoryPropertyString = categoryPropertyObj.ToString();
        }

        if (categoryPropertyString.Length > 0)
        {
          // Read the string property into a number
          if (SystemInfo.TryParse(categoryPropertyString, out short shortVal))
          {
            category = shortVal;
          }
          else
          {
            ErrorHandler.Error($"Unable to parse event category property [{categoryPropertyString}].");
          }
        }
      }
    }

    // Write to the event log
    try
    {
      string escaped = RenderLoggingEvent(loggingEvent).EscapeNulCharacters();
      int maxSize = GetMaxMessageSize();
      string eventTxt = PrepareEventText(escaped, maxSize);
      if (eventTxt.Length < escaped.Length)
      {
        // The service itself reports neither a truncated nor a dropped record.
        ErrorHandler.Error($"""
          Truncated a logging event from {escaped.Length} to {eventTxt.Length} characters for log [{LogName}]
          using source [{ApplicationName}]. The end of what the layout rendered is not in the record.
          """);
      }

      EventLogEntryType entryType = GetEntryType(loggingEvent.Level);

      using (SecurityContext?.Impersonate(this))
      {
        _writeEntry(ApplicationName, eventTxt, entryType, eventId, category);
      }
    }
    catch (Exception e) when (!e.IsFatal())
    {
      ErrorHandler.Error($"Unable to write to event log [{LogName}] using source [{ApplicationName}]", e);
    }
  }

  /// <summary>
  /// Reads the <c>EventID</c> property of the event. A value the event log does not accept is reported,
  /// and <see cref="EventId"/> is used instead.
  /// </summary>
  /// <param name="loggingEvent">The event to log.</param>
  /// <returns>The ID to write the event with.</returns>
  private int GetEventId(LoggingEvent loggingEvent)
  {
    if (loggingEvent.LookupProperty("EventID") is not object property)
    {
      return EventId;
    }

    if (property is not int eventId)
    {
      string text = property.ToString();
      if (text.Length == 0)
      {
        return EventId;
      }

      if (!SystemInfo.TryParse(text, out eventId))
      {
        ErrorHandler.Error($"Unable to parse event ID property [{text}].");
        return EventId;
      }
    }

    if (eventId is < 0 or > ushort.MaxValue)
    {
      ErrorHandler.Error($"Event ID property [{eventId}] is outside the range 0 to {ushort.MaxValue}.");
      return EventId;
    }

    return eventId;
  }

  /// <summary>
  /// Escapes the NUL characters and then applies the message size limit.
  /// </summary>
  /// <param name="rendered">The rendered event.</param>
  /// <param name="maxSize">The largest message the event log accepts, in characters.</param>
  /// <returns>The text to write, ending in <c>...[truncated]</c> when it was cut.</returns>
  /// <remarks>
  /// <para>
  /// The order matters. <c>ReportEventW</c> takes a null terminated string, so a NUL in content
  /// ends the stored record there, and escaping doubles each NUL, so escaping after the limit was
  /// applied could push the message back over it.
  /// </para>
  /// </remarks>
  private static string PrepareEventText(string rendered, int maxSize)
    => rendered.EscapeNulCharacters().TruncateToBytes(Encoding.Unicode, maxSize * 2, out _);

  /// <summary>
  /// The largest message this appender may hand to the event log.
  /// </summary>
  /// <returns>What is left of the record budget once the names are spent from it.</returns>
  /// <remarks>
  /// Computed, not a constant: <see cref="ApplicationName"/> defaults to the app domain name, so
  /// the consumer's assembly name comes out of the budget. The machine name is subtracted on the
  /// assumption that it counts, which cannot be tested without renaming a machine.
  /// </remarks>
  private int GetMaxMessageSize()
  {
    string machineName = MachineName == "." ? Environment.MachineName : MachineName;
    int budget = MaxEventlogMessageSize
      - LogName.Length
      - ApplicationName.Length
      - machineName.Length
      - MaxEventlogMessageSizeMargin;
    return Math.Max(budget, 0);
  }

  /// <summary>
  /// This appender requires a <see cref="Layout"/> to be set.
  /// </summary>
  /// <value><see langword="true"/></value>
  protected override bool RequiresLayout => true;

  /// <summary>
  /// Get the equivalent <see cref="EventLogEntryType"/> for a <see cref="Level"/> <paramref name="level"/>
  /// </summary>
  /// <param name="level">the Level to convert to an EventLogEntryType</param>
  /// <returns>The equivalent <see cref="EventLogEntryType"/> for a <see cref="Level"/> <paramref name="level"/></returns>
  /// <remarks>
  /// Because there are fewer applicable <see cref="EventLogEntryType"/>
  /// values to use in logging levels than there are in the 
  /// <see cref="Level"/> this is a one way mapping. There is
  /// a loss of information during the conversion.
  /// </remarks>
  public virtual EventLogEntryType GetEntryType(Level? level)
  {
    // see if there is a specified lookup.
    if (_levelMapping.Lookup(level) is Level2EventLogEntryType entryType)
    {
      return entryType.EventLogEntryType;
    }

    // Use default behavior
    if (level is null)
    {
      // Default setting
      return EventLogEntryType.Information;
    }

    if (level >= Level.Error)
    {
      return EventLogEntryType.Error;
    }

    if (level == Level.Warn)
    {
      return EventLogEntryType.Warning;
    }

    // Default setting
    return EventLogEntryType.Information;
  }

  /// <summary>
  /// Mapping from level object to EventLogEntryType
  /// </summary>
  private readonly LevelMapping _levelMapping = new();

  /// <summary>
  /// Writes the entry. A field, so that a test sees what reaches the event log.
  /// </summary>
  private readonly Action<string, string, EventLogEntryType, int, short> _writeEntry = EventLog.WriteEntry;

  /// <summary>
  /// A class to act as a mapping between the level that a logging call is made at and
  /// the color it should be displayed as.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Defines the mapping between a level and its event log entry type.
  /// </para>
  /// </remarks>
  public class Level2EventLogEntryType : LevelMappingEntry
  {
    /// <summary>
    /// The <see cref="EventLogEntryType"/> for this entry
    /// </summary>
    public EventLogEntryType EventLogEntryType { get; set; }
  }

  /// <summary>
  /// The fully qualified type of the EventLogAppender class.
  /// </summary>
  /// <remarks>
  /// Used by the internal logger to record the Type of the
  /// log message.
  /// </remarks>
  private static readonly Type _declaringType = typeof(EventLogAppender);

  /// <summary>
  /// The maximum size the operating system supports for an event log message.
  /// </summary>
  /// <remarks>
  /// Measured on Windows 11 build 26200: a record is stored while message plus log name plus
  /// source stays within this, and one character more stores nothing. The 32766 that .NET itself
  /// checks for is wrong and corrupts the log.
  /// </remarks>
  private const int MaxEventlogMessageSize = 31736;

  /// <summary>
  /// Held back from the computed limit. Crossing it discards the record silently, consumes the
  /// log's space anyway, and has been seen to leave the log unreadable.
  /// </summary>
  private const int MaxEventlogMessageSizeMargin = 1024;

}
#endif // NET462_OR_GREATER