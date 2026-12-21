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
using System.Configuration;
using System.Data;
using System.IO;

using log4net.Appender.Internal;
using log4net.Util;
using log4net.Layout;
using log4net.Core;

namespace log4net.Appender;

/// <summary>
/// Appender that logs to a database.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AdoNetAppender"/> appends logging events to a table within a
/// database. The appender can be configured to specify the connection 
/// string by setting the <see cref="ConnectionString"/> property. 
/// The connection type (provider) can be specified by setting the <see cref="ConnectionType"/>
/// property. For more information on database connection strings for
/// your specific database see <a href="http://www.connectionstrings.com/">http://www.connectionstrings.com/</a>.
/// </para>
/// <para>
/// Records are written into the database either using a prepared
/// statement or a stored procedure. The <see cref="CommandType"/> property
/// is set to <see cref="CommandType.Text"/> (<c>System.Data.CommandType.Text</c>) to specify a prepared statement
/// or to <see cref="CommandType.StoredProcedure"/> (<c>System.Data.CommandType.StoredProcedure</c>) to specify a stored
/// procedure.
/// </para>
/// <para>
/// The prepared statement text or the name of the stored procedure
/// must be set in the <see cref="CommandText"/> property.
/// </para>
/// <para>
/// The prepared statement or stored procedure can take a number
/// of parameters. Parameters are added using the <see cref="AddParameter"/>
/// method. This adds a single <see cref="AdoNetAppenderParameter"/> to the
/// ordered list of parameters. The <see cref="AdoNetAppenderParameter"/>
/// type may be subclassed if required to provide database specific
/// functionality. The <see cref="AdoNetAppenderParameter"/> specifies
/// the parameter name, database type, size, and how the value should
/// be generated using a <see cref="ILayout"/>.
/// </para>
/// </remarks>
/// <example>
/// An example of a SQL Server table that could be logged to:
/// <code language="sql">
/// create table dbo.Log
/// (
///   Id bigint identity (1, 1) not null,
///   LogDate datetime not null,
///   Thread nvarchar(255) not null,
///   LogLevel nvarchar(50) not null,
///   Logger nvarchar(255) not null,
///   LogMessage nvarchar(2000) not null,
///   Exception nvarchar(2000) null,
///   constraint Log_PKEY primary key (Id)
/// ) with (data_compression = page)
/// </code>
/// </example>
/// <example>
/// An example configuration to log to the above table:
/// <code language="xml"><![CDATA[
/// <appender name="AdoNetAppender" type="log4net.Appender.AdoNetAppender">
///   <bufferSize value="100"/>
/// 	<connectionType value="Microsoft.Data.SqlClient.SqlConnection, Microsoft.Data.SqlClient"/>
///   <connectionString value="data source=[database server];initial catalog=[database name];integrated security=false;persist security info=True;User ID=[user];Password=[password]"/>
///   <commandText value="insert into dbo.Log (LogDate, Thread, LogLevel, Logger, LogMessage, Exception) values (@LogDate, @Thread, @LogLevel, @Logger, @LogMessage, @Exception)"/>
///   <parameter>
///     <parameterName value="@LogDate"/>
///     <dbType value="DateTime"/>
///     <layout type="log4net.Layout.RawTimeStampLayout"/>
///   </parameter>
///   <parameter>
///     <parameterName value="@Thread"/>
///     <dbType value="String"/>
///     <size value="255"/>
///     <layout type="log4net.Layout.PatternLayout">
///       <conversionPattern value="%thread"/>
///     </layout>
///   </parameter>
///   <parameter>
///     <parameterName value="@LogLevel"/>
///     <dbType value="String"/>
///     <size value="50"/>
///     <layout type="log4net.Layout.PatternLayout">
///       <conversionPattern value="%level"/>
///     </layout>
///   </parameter>
///   <parameter>
///     <parameterName value="@Logger"/>
///     <dbType value="String"/>
///     <size value="255"/>
///     <layout type="log4net.Layout.PatternLayout">
///       <conversionPattern value="%logger"/>
///     </layout>
///   </parameter>
///   <parameter>
///     <parameterName value="@LogMessage"/>
///     <dbType value="String"/>
///     <size value="2000"/>
///     <layout type="log4net.Layout.PatternLayout">
///       <conversionPattern value="%message"/>
///     </layout>
///   </parameter>
///   <parameter>
///     <parameterName value="@Exception"/>
///     <dbType value="String"/>
///     <size value="2000"/>
///     <layout type="log4net.Layout.ExceptionLayout"/>
///   </parameter>
/// </appender>
/// ]]></code>
/// </example>
/// <author>Julian Biddle</author>
/// <author>Nicko Cadell</author>
/// <author>Gert Driesen</author>
/// <author>Lance Nehring</author>
public class AdoNetAppender : BufferingAppenderSkeleton
{
  /// <summary> 
  /// Initializes a new instance of the <see cref="AdoNetAppender" /> class.
  /// </summary>
  /// <remarks>
  /// Public default constructor to initialize a new instance of this class.
  /// </remarks>
  public AdoNetAppender()
  {
    ConnectionType = "System.Data.OleDb.OleDbConnection, System.Data, Version=1.0.3300.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
    UseTransactions = true;
    CommandType = CommandType.Text;
    ReconnectOnError = false;
  }

  /// <summary>
  /// Gets or sets the database connection string that is used to connect to 
  /// the database.
  /// </summary>
  /// <value>
  /// The database connection string used to connect to the database.
  /// </value>
  /// <remarks>
  /// <para>
  /// The connections string is specific to the connection type.
  /// See <see cref="ConnectionType"/> for more information.
  /// </para>
  /// </remarks>
  /// <example>
  /// Connection string for MS Access via ODBC:
  /// <code>"DSN=MS Access Database;UID=admin;PWD=;SystemDB=C:\data\System.mdw;SafeTransactions = 0;FIL=MS Access;DriverID = 25;DBQ=C:\data\train33.mdb"</code>
  /// </example>
  /// <example>
  /// Another connection string for MS Access via ODBC:
  /// <code>"Driver={Microsoft Access Driver (*.mdb)};DBQ=C:\Work\cvs_root\log4net-1.2\access.mdb;UID=;PWD=;"</code>
  /// </example>
  /// <example>
  /// Connection string for MS Access via OLE DB:
  /// <code>"Provider=Microsoft.Jet.OLEDB.4.0;Data Source=C:\Work\cvs_root\log4net-1.2\access.mdb;User Id=;Password=;"</code>
  /// </example>
  public string? ConnectionString { get; set; }

  /// <summary>
  /// The appSettings key from App.Config that contains the connection string.
  /// </summary>
  public string? AppSettingsKey { get; set; }

  /// <summary>
  /// The connectionStrings key from App.Config that contains the connection string.
  /// </summary>
  public string? ConnectionStringName { get; set; }

  /// <summary>
  /// Gets or sets the type name of the <see cref="IDbConnection"/> connection
  /// that should be created.
  /// </summary>
  /// <value>
  /// The type name of the <see cref="IDbConnection"/> connection.
  /// </value>
  /// <remarks>
  /// <para>
  /// The type name of the ADO.NET provider to use.
  /// </para>
  /// <para>
  /// The default is to use the OLE DB provider.
  /// </para>
  /// </remarks>
  /// <example>
  /// Use the OLE DB Provider. This is the default value.
  /// <code>System.Data.OleDb.OleDbConnection, System.Data, Version=1.0.3300.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</code>
  /// </example>
  /// <example>
  /// Use the MS SQL Server Provider. 
  /// <code>System.Data.SqlClient.SqlConnection, System.Data, Version=1.0.3300.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</code>
  /// </example>
  /// <example>
  /// Use the ODBC Provider. 
  /// <code>Microsoft.Data.Odbc.OdbcConnection,Microsoft.Data.Odbc,version=1.0.3300.0,publicKeyToken=b77a5c561934e089,culture=neutral</code>
  /// This is an optional package that you can download from 
  /// <a href="http://msdn.microsoft.com/downloads">http://msdn.microsoft.com/downloads</a> 
  /// search for <b>ODBC .NET Data Provider</b>.
  /// </example>
  /// <example>
  /// Use the Oracle Provider. 
  /// <code>System.Data.OracleClient.OracleConnection, System.Data.OracleClient, Version=1.0.3300.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</code>
  /// This is an optional package that you can download from 
  /// <a href="http://msdn.microsoft.com/downloads">http://msdn.microsoft.com/downloads</a> 
  /// search for <b>.NET Managed Provider for Oracle</b>.
  /// </example>
  public string ConnectionType { get; set; }

  /// <summary>
  /// Gets or sets the command text that is used to insert logging events
  /// into the database.
  /// </summary>
  /// <value>
  /// The command text used to insert logging events into the database.
  /// </value>
  /// <remarks>
  /// <para>
  /// Either the text of the prepared statement or the
  /// name of the stored procedure to execute to write into
  /// the database.
  /// </para>
  /// <para>
  /// The <see cref="CommandType"/> property determines if
  /// this text is a prepared statement or a stored procedure.
  /// </para>
  /// <para>
  /// If this property is not set, the command text is retrieved by invoking
  /// <see cref="GetLogStatement(LoggingEvent)"/>.
  /// </para>
  /// <para>
  /// Setting this property is strongly recommended. Without it every event is turned into
  /// a complete SQL statement by the <see cref="AppenderSkeleton.Layout"/> and executed as
  /// it is. Layouts perform no SQL quoting or escaping and offer no way to add it, so any
  /// content that reaches a log statement - a user name or a request parameter, for
  /// example - is executed as part of the statement, with the privileges of the appender's
  /// connection. Use this property together with <see cref="AdoNetAppenderParameter"/>
  /// bindings, which pass the content as database parameters instead.
  /// </para>
  /// </remarks>
  public string? CommandText { get; set; }

  /// <summary>
  /// Gets or sets the command type to execute.
  /// </summary>
  /// <value>
  /// The command type to execute.
  /// </value>
  /// <remarks>
  /// <para>
  /// This value may be either <see cref="CommandType.Text"/> (<c>System.Data.CommandType.Text</c>) to specify
  /// that the <see cref="CommandText"/> is a prepared statement to execute, 
  /// or <see cref="CommandType.StoredProcedure"/> (<c>System.Data.CommandType.StoredProcedure</c>) to specify that the
  /// <see cref="CommandText"/> property is the name of a stored procedure
  /// to execute.
  /// </para>
  /// <para>
  /// The default value is <see cref="CommandType.Text"/> (<c>System.Data.CommandType.Text</c>).
  /// </para>
  /// </remarks>
  public CommandType CommandType { get; set; }

  /// <summary>
  /// Should transactions be used to insert logging events in the database.
  /// </summary>
  /// <value>
  /// <see langword="true"/> if transactions should be used to insert logging events in
  /// the database, otherwise <see langword="false"/>. The default value is <see langword="true"/>.
  /// </value>
  /// <remarks>
  /// <para>
  /// Gets or sets a value that indicates whether transactions should be used
  /// to insert logging events in the database.
  /// </para>
  /// <para>
  /// When set a single transaction will be used to insert the buffered events
  /// into the database. Otherwise each event will be inserted without using
  /// an explicit transaction.
  /// </para>
  /// </remarks>
  public bool UseTransactions { get; set; }

  /// <summary>
  /// Gets or sets the <see cref="SecurityContext"/> used to call the NetSend method.
  /// </summary>
  /// <value>
  /// The <see cref="SecurityContext"/> used to call the NetSend method.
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
  /// Should this appender try to reconnect to the database on error.
  /// </summary>
  /// <value>
  /// <see langword="true"/> if the appender should try to reconnect to the database after an
  /// error has occurred, otherwise <see langword="false"/>. The default value is <see langword="false"/>, 
  /// i.e. not to try to reconnect.
  /// </value>
  /// <remarks>
  /// <para>
  /// The default behaviour is for the appender not to try to reconnect to the
  /// database if an error occurs. Subsequent logging events are discarded.
  /// </para>
  /// <para>
  /// To force the appender to attempt to reconnect to the database set this
  /// property to <see langword="true"/>. A batch whose connection fails is then completed over one
  /// new connection.
  /// </para>
  /// <note>
  /// When the appender attempts to connect to the database there may be a
  /// delay of up to the connection timeout specified in the connection string.
  /// This delay will block the calling application's thread. 
  /// Until the connection can be reestablished this potential delay may occur multiple times.
  /// </note>
  /// </remarks>
  public bool ReconnectOnError { get; set; }

  /// <summary>
  /// Gets or sets the underlying <see cref="IDbConnection" />.
  /// </summary>
  /// <value>
  /// The underlying <see cref="IDbConnection" />.
  /// </value>
  /// <remarks>
  /// <see cref="AdoNetAppender" /> creates a <see cref="IDbConnection" /> to insert 
  /// logging events into a database.  Classes deriving from <see cref="AdoNetAppender" /> 
  /// can use this property to get or set this <see cref="IDbConnection" />.  Use the 
  /// underlying <see cref="IDbConnection" /> returned from <see cref="Connection" /> if 
  /// you require access beyond that which <see cref="AdoNetAppender" /> provides.
  /// </remarks>
  protected IDbConnection? Connection { get; set; }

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
    base.ActivateOptions();

    if (string.IsNullOrWhiteSpace(CommandText))
    {
      // Without CommandText every event is turned into a complete SQL statement by the
      // Layout and executed as it is. Layouts do not quote or escape anything, so a single
      // quote anywhere in the logged content changes the statement that gets executed.
      LogLog.Error(_declaringType,
        $"AdoNetAppender [{Name}]: CommandText is not configured, so the rendered Layout is executed as the SQL statement. "
        + "Layouts perform no SQL quoting, which makes this mode open to SQL injection from logged content. "
        + "Configure CommandText together with AdoNetAppenderParameter bindings instead, which pass the content as database parameters.");
    }

    SecurityContext ??= SecurityContextProvider.DefaultProvider.CreateSecurityContext(this);

    _databaseAcceptedAnEvent = false;
    InitializeDatabaseConnection();
  }

  /// <summary>
  /// Override the parent method to close the database
  /// </summary>
  /// <remarks>
  /// <para>
  /// Closes the database command and database connection.
  /// </para>
  /// </remarks>
  protected override void OnClose()
  {
    base.OnClose();
    DisposeConnection();
  }

  /// <summary>
  /// Inserts the events into the database.
  /// </summary>
  /// <param name="events">The events to insert into the database.</param>
  /// <remarks>
  /// <para>
  /// Insert all the events specified in the <paramref name="events"/>
  /// array into the database.
  /// </para>
  /// </remarks>
  protected override void SendBuffer(LoggingEvent[] events)
  {
    events.EnsureNotNull();

    _canReconnect = ReconnectOnError;
    if (!IsConnectionOpen && !TryReconnect())
    {
      ReportDiscardedEvents(events.Length);
      return;
    }

    // The reconnect before the batch does not count as the one inside it.
    _canReconnect = ReconnectOnError;

    if (!UseTransactions)
    {
      // Send without transaction
      SendBuffer(null, events);
    }
    else if (!TrySendInTransaction(events))
    {
      // The events have already been removed from the buffer, so a rolled back
      // transaction would lose all of them - including the events logged before the one
      // the database rejected. Retry them one by one, outside the failed transaction,
      // so that only the events the database actually rejects are lost.
      SendBufferPerEvent(events, 0);
    }
  }

  /// <summary>
  /// Writes the events in one transaction, and reports and rolls back a failure.
  /// </summary>
  /// <returns><see langword="true"/> when the transaction was committed.</returns>
  private bool TrySendInTransaction(LoggingEvent[] events)
  {
    IDbTransaction? dbTran = null;
    try
    {
      // Inside the try: a connection that fails here must reach the retry as well.
      dbTran = Connection.EnsureNotNull().BeginTransaction();
      SendBuffer(dbTran, events);

      // commit transaction
      dbTran.Commit();
      return true;
    }
    catch (Exception ex) when (!ex.IsFatal())
    {
      // rollback the transaction
      try
      {
        dbTran?.Rollback();
      }
      catch (Exception inner) when (!inner.IsFatal())
      {
        // Ignore exception
      }

      // Can't insert into the database. That's a bad thing
      ErrorHandler.Error("Exception while writing to database", ex);
      return false;
    }
    finally
    {
      try
      {
        dbTran?.Dispose();
      }
      catch (Exception ex) when (!ex.IsFatal())
      {
        // Must not keep the caller from the retry.
        LogLog.Warn(_declaringType, "Exception while disposing the transaction", ex);
      }
    }
  }

  /// <summary>
  /// Adds a parameter to the command.
  /// </summary>
  /// <param name="parameter">The parameter to add to the command.</param>
  /// <remarks>
  /// <para>
  /// Adds a parameter to the ordered list of command parameters.
  /// </para>
  /// </remarks>
  public void AddParameter(AdoNetAppenderParameter parameter) => m_parameters.Add(parameter);

  /// <summary>
  /// Writes the events to the database using the transaction specified.
  /// </summary>
  /// <param name="dbTran">The transaction that the events will be executed under.</param>
  /// <param name="events">The array of events to insert into the database.</param>
  /// <remarks>
  /// <para>
  /// The transaction argument can be <see langword="null"/> if the appender has been
  /// configured not to use transactions. See <see cref="UseTransactions"/>
  /// property for more information.
  /// </para>
  /// <para>
  /// An override that runs its own inserts keeps the retry from learning that the database accepted
  /// one, so five failures in a row always discard the remaining events.
  /// </para>
  /// </remarks>
  protected virtual void SendBuffer(IDbTransaction? dbTran, LoggingEvent[] events)
  {
    events.EnsureNotNull();
    if (dbTran is null && !IsConnectionOpen)
    {
      // An override that writes in portions gets here after a portion lost the connection.
      SendBufferPerEvent(events, 0);
      return;
    }

    int next = 0;
    if (!string.IsNullOrWhiteSpace(CommandText))
    {
      IDbCommand dbCmd = Connection.EnsureNotNull().CreateCommand();
      try
      {
        dbCmd.CommandText = CommandText;
        dbCmd.CommandType = CommandType;
        if (dbTran is not null)
        {
          dbCmd.Transaction = dbTran;
        }
        try
        {
          // prepare the command, which is significantly faster
          Prepare(dbCmd);
        }
        catch (Exception)
        {
          if (dbTran is not null)
          {
            // rethrow exception in transaction mode, cuz now transaction is in failed state
            throw;
          }
          // ignore prepare exceptions as they can happen without affecting actual logging, eg on npgsql
        }

        // run for all events
        for (; next < events.Length && !IsLeftToRetry(dbTran); next++)
        {
          try
          {
            // No need to clear dbCmd.Parameters, just use existing.
            // Set the parameter values
            foreach (AdoNetAppenderParameter param in m_parameters)
            {
              param.FormatValue(dbCmd, events[next]);
            }

            // Execute the query
            dbCmd.ExecuteNonQuery();
            _databaseAcceptedAnEvent = true;
          }
          catch (Exception ex) when (dbTran is null && !ex.IsFatal())
          {
            // Without a transaction every event stands alone, so an event the database
            // rejects must not stop the remaining events from being written. In transaction
            // mode the exception has to propagate - the transaction is in a failed state -
            // and SendBuffer retries the events individually after the rollback.
            _eventFailed = true;
            ErrorHandler.Error("Exception while writing a logging event to the database. Continuing with the remaining events.", ex);
          }
        }
      }
      finally
      {
        DisposeCommand(dbCmd, dbTran);
      }
    }
    else
    {
      // create a new command
      IDbCommand dbCmd = Connection!.CreateCommand();
      try
      {
        if (dbTran is not null)
        {
          dbCmd.Transaction = dbTran;
        }
        // run for all events
        for (; next < events.Length && !IsLeftToRetry(dbTran); next++)
        {
          try
          {
            // Get the command text from the Layout
            string logStatement = GetLogStatement(events[next]);

            LogLog.Debug(_declaringType, $"LogStatement [{logStatement}]");

            dbCmd.CommandText = logStatement;
            dbCmd.ExecuteNonQuery();
            _databaseAcceptedAnEvent = true;
          }
          catch (Exception ex) when (dbTran is null && !ex.IsFatal())
          {
            // See the parameterized path above: contain per-event failures outside transactions.
            _eventFailed = true;
            ErrorHandler.Error("Exception while writing a logging event to the database. Continuing with the remaining events.", ex);
          }
        }
      }
      finally
      {
        DisposeCommand(dbCmd, dbTran);
      }
    }

    // Only now: the command is disposed before its connection is replaced.
    if (next < events.Length)
    {
      SendBufferPerEvent(events, next);
    }
  }

  /// <summary>
  /// Writes each event with its own command, so that an event the database rejects only
  /// loses itself.
  /// </summary>
  /// <param name="events">The events to insert into the database.</param>
  /// <param name="firstIndex">The index of the first event to write.</param>
  /// <remarks>
  /// <para>
  /// Used as the fallback after a transactional batch failed and was rolled back, and for the
  /// events behind a connection that was lost without a transaction. The
  /// events are sent without a transaction and failures are reported to the
  /// <see cref="AppenderSkeleton.ErrorHandler"/>. A rejected event loses only itself, unless the
  /// database has not accepted an insert since <see cref="ActivateOptions"/>: five failures in a
  /// row then discard the remaining events.
  /// </para>
  /// <para>
  /// Note that this makes delivery at-least-once rather than exactly-once: if the batch
  /// failed after the database had already applied some of its statements - for example
  /// when the commit itself failed but the rollback did not take effect - those events are
  /// written a second time here. Duplicated events are preferred over silently losing the
  /// whole buffer.
  /// </para>
  /// </remarks>
  private void SendBufferPerEvent(LoggingEvent[] events, int firstIndex)
  {
    int failuresInARow = 0;
    for (int i = firstIndex; i < events.Length; i++)
    {
      if (!IsConnectionOpen && !TryReconnect())
      {
        // The connection failed rather than a single event - nothing more can be written.
        ReportDiscardedEvents(events.Length - i);
        return;
      }

      _eventFailed = false;
      try
      {
        SendBuffer(null, [events[i]]);
      }
      catch (Exception ex) when (!ex.IsFatal())
      {
        _eventFailed = true;
        ErrorHandler.Error("Exception while writing a logging event to the database. The event has been dropped.", ex);
      }

      if (!_eventFailed)
      {
        failuresInARow = 0;
      }
      else if (++failuresInARow >= MaxFailuresInARow && !_databaseAcceptedAnEvent)
      {
        // Only while the database has never accepted an insert: a run of rejected content must not cost the events behind it.
        ErrorHandler.Error(
          $"Giving up on the remaining logging events after {failuresInARow} consecutive failures.");
        return;
      }
    }
  }

  /// <summary>
  /// Set by the contained per-event failure path in <see cref="SendBuffer(IDbTransaction, LoggingEvent[])"/>,
  /// which reports rather than throws, so <see cref="SendBufferPerEvent"/> can count failures.
  /// </summary>
  private bool _eventFailed;

  /// <summary>
  /// Set once an insert executed since <see cref="ActivateOptions"/>, rolled back or not, since it
  /// proves table and permission. A reconnect does not clear it, so a database that fails later
  /// costs one round trip per event.
  /// </summary>
  private bool _databaseAcceptedAnEvent;

  private const int MaxFailuresInARow = 5;

  /// <summary>
  /// Disposes the command. Without a transaction a failure is only logged: it must not keep the events behind a lost
  /// connection from their retry.
  /// </summary>
  private static void DisposeCommand(IDbCommand dbCmd, IDbTransaction? dbTran)
  {
    try
    {
      dbCmd.Dispose();
    }
    catch (Exception ex) when (dbTran is null && !ex.IsFatal())
    {
      LogLog.Warn(_declaringType, "Exception while disposing the command", ex);
    }
  }

  private void ReportDiscardedEvents(int count)
    => ErrorHandler.Error($"The database connection is not open. Logging events discarded: {count}.");

  private bool IsConnectionOpen => Connection is { State: ConnectionState.Open };

  /// <summary>
  /// Whether a lost connection leaves the next event to <see cref="SendBufferPerEvent"/>, which can
  /// reconnect. A transaction fails as a whole instead.
  /// </summary>
  private bool IsLeftToRetry(IDbTransaction? dbTran) => dbTran is null && _canReconnect && !IsConnectionOpen;

  /// <summary>
  /// Opens a new connection, at most once until <see cref="_canReconnect"/> is set again.
  /// </summary>
  /// <returns><see langword="true"/> when the new connection is open.</returns>
  private bool TryReconnect()
  {
    if (!_canReconnect)
    {
      return false;
    }

    _canReconnect = false;
    LogLog.Debug(_declaringType, $"Attempting to reconnect to database. Current Connection State: {((Connection is null) ? SystemInfo.NullText : Connection.State.ToString())}");
    InitializeDatabaseConnection();
    return IsConnectionOpen;
  }

  /// <summary>
  /// Limits a batch to one reconnect, so a database that drops every connection does not cost a connect per event.
  /// </summary>
  private bool _canReconnect;

  /// <summary>
  /// Prepare entire database command object to be executed.
  /// </summary>
  /// <param name="dbCmd">The command to prepare.</param>
  protected virtual void Prepare(IDbCommand dbCmd)
  {
    // npgsql require parameters to prepare command
    foreach (AdoNetAppenderParameter parameter in m_parameters)
    {
      parameter.Prepare(dbCmd);
    }

    dbCmd.EnsureNotNull().Prepare();
  }

  /// <summary>
  /// Formats the log message into database statement text.
  /// </summary>
  /// <param name="logEvent">The event being logged.</param>
  /// <remarks>
  /// <para>
  /// This method can be overridden by subclasses to provide
  /// more control over the format of the database statement.
  /// </para>
  /// <para>
  /// The returned text is executed as the SQL statement without any quoting, so an override
  /// that interpolates event content has to escape that content itself. Prefer configuring
  /// <see cref="CommandText"/> with <see cref="AdoNetAppenderParameter"/> bindings over
  /// generating statement text here.
  /// </para>
  /// </remarks>
  /// <returns>
  /// Text that can be passed to a <see cref="IDbCommand"/>.
  /// </returns>
  protected virtual string GetLogStatement(LoggingEvent logEvent)
  {
    if (Layout is null)
    {
      ErrorHandler.Error("AdoNetAppender: No Layout specified.");
      return "";
    }
    else
    {
      using StringWriter writer = new(System.Globalization.CultureInfo.InvariantCulture);
      Layout.Format(writer, logEvent);
      return writer.ToString();
    }
  }

  /// <summary>
  /// Creates an <see cref="IDbConnection"/> instance used to connect to the database.
  /// </summary>
  /// <remarks>
  /// This method is called whenever a new IDbConnection is needed (i.e. when a reconnect is necessary).
  /// </remarks>
  /// <param name="connectionType">The <see cref="Type"/> of the <see cref="IDbConnection"/> object.</param>
  /// <param name="connectionString">The connectionString output from the ResolveConnectionString method.</param>
  /// <returns>An <see cref="IDbConnection"/> instance with a valid connection string.</returns>
  protected virtual IDbConnection CreateConnection(Type connectionType, string connectionString)
  {
    IDbConnection connection = Activator.CreateInstance(connectionType).EnsureIs<IDbConnection>();
    connection.ConnectionString = connectionString;
    return connection;
  }

  /// <summary>
  /// Resolves the connection string from the ConnectionString, ConnectionStringName, or AppSettingsKey
  /// property.
  /// </summary>
  /// <param name="connectionStringContext">Additional information describing the connection string.</param>
  /// <returns>A connection string used to connect to the database.</returns>
  protected virtual string ResolveConnectionString(out string connectionStringContext)
  {
    if (ConnectionString is { Length: > 0 })
    {
      connectionStringContext = "ConnectionString";
      return ConnectionString;
    }

    if (!string.IsNullOrEmpty(ConnectionStringName))
    {
      ConnectionStringSettings settings = ConfigurationManager.ConnectionStrings[ConnectionStringName!];
      if (settings is not null)
      {
        connectionStringContext = "ConnectionStringName";
        return settings.ConnectionString;
      }
      else
      {
        throw new LogException($"Unable to find [{ConnectionStringName}] ConfigurationManager.ConnectionStrings item");
      }
    }

    if (AppSettingsKey is { Length: > 0 })
    {
      connectionStringContext = "AppSettingsKey";
      string? appSettingsConnectionString = SystemInfo.GetAppSetting(AppSettingsKey);
      if (string.IsNullOrEmpty(appSettingsConnectionString))
      {
        throw new LogException($"Unable to find [{AppSettingsKey}] AppSettings key.");
      }
      return appSettingsConnectionString!;
    }

    connectionStringContext = "Unable to resolve connection string from ConnectionString, ConnectionStrings, or AppSettings.";
    return string.Empty;
  }

  /// <summary>
  /// Retrieves the class type of the ADO.NET provider.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Gets the Type of the ADO.NET provider to use to connect to the
  /// database. This method resolves the type specified in the 
  /// <see cref="ConnectionType"/> property.
  /// </para>
  /// <para>
  /// Subclasses can override this method to return a different type
  /// if necessary.
  /// </para>
  /// </remarks>
  /// <returns>The <see cref="Type"/> of the ADO.NET provider</returns>
  protected virtual Type ResolveConnectionType()
  {
    try
    {
      if (SystemInfo.GetTypeFromString(ConnectionType, true, false) is Type t)
      {
        return t;
      }
      throw new InvalidOperationException($"Connection type {ConnectionType} was not found in any assembly");
    }
    catch (Exception ex)
    {
      ErrorHandler.Error($"Failed to load connection type [{ConnectionType}]", ex);
      throw;
    }
  }

  /// <summary>
  /// Connects to the database.
  /// </summary>    
  private void InitializeDatabaseConnection()
  {
    string connectionStringContext = "Unable to determine connection string context.";
    string resolvedConnectionString = string.Empty;

    try
    {
      DisposeConnection();

      // Set the connection string
      resolvedConnectionString = ResolveConnectionString(out connectionStringContext);

      Connection = CreateConnection(ResolveConnectionType(), resolvedConnectionString);

      using (SecurityContext?.Impersonate(this))
      {
        // Open the database connection
        Connection.Open();
      }
    }
    catch (Exception e) when (!e.IsFatal())
    {
      // Sadly, your connection string is bad.
      ErrorHandler.Error($"Could not open database connection [{Redact.ConnectionString(resolvedConnectionString)}]. Connection string context [{connectionStringContext}].", e);

      Connection = null;
    }
  }

  /// <summary>
  /// Cleanup the existing connection.
  /// </summary>
  /// <remarks>
  /// Calls the IDbConnection's <see cref="IDbConnection.Close"/> method.
  /// </remarks>
  private void DisposeConnection()
  {
    if (Connection is not null)
    {
      try
      {
        Connection.Close();
      }
      catch (Exception ex) when (!ex.IsFatal())
      {
        LogLog.Warn(_declaringType, "Exception while disposing cached connection object", ex);
      }
      Connection = null;
    }
  }

  /// <summary>
  /// The list of <see cref="AdoNetAppenderParameter"/> objects.
  /// </summary>
  /// <remarks>
  /// <para>
  /// The list of <see cref="AdoNetAppenderParameter"/> objects.
  /// </para>
  /// </remarks>
  // ReSharper disable once InconsistentNaming
  // ReSharper disable once FieldCanBeMadeReadOnly.Global
  // ReSharper disable once MemberCanBePrivate.Global
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1002:Do not expose generic lists")]
  protected List<AdoNetAppenderParameter> m_parameters = [];

  /// <summary>
  /// The fully qualified type of the AdoNetAppender class.
  /// </summary>
  /// <remarks>
  /// Used by the internal logger to record the Type of the
  /// log message.
  /// </remarks>
  private static readonly Type _declaringType = typeof(AdoNetAppender);
}

/// <summary>
/// Parameter type used by the <see cref="AdoNetAppender"/>.
/// </summary>
/// <remarks>
/// <para>
/// This class provides the basic database parameter properties
/// as defined by the <see cref="IDbDataParameter"/> interface.
/// </para>
/// <para>This type can be subclassed to provide database specific
/// functionality. The two methods that are called externally are
/// <see cref="Prepare"/> and <see cref="FormatValue"/>.
/// </para>
/// </remarks>
public class AdoNetAppenderParameter
{
  /// <summary>
  /// Initializes a new instance of the <see cref="AdoNetAppenderParameter" /> class.
  /// </summary>
  /// <remarks>
  /// Default constructor for the AdoNetAppenderParameter class.
  /// </remarks>
  public AdoNetAppenderParameter()
  {
    Precision = 0;
    Scale = 0;
    Size = 0;
  }

  /// <summary>
  /// Gets or sets the name of this parameter.
  /// </summary>
  /// <value>
  /// The name of this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The name of this parameter. The parameter name
  /// must match up to a named parameter to the SQL stored procedure
  /// or prepared statement.
  /// </para>
  /// </remarks>
  public string? ParameterName { get; set; }

  /// <summary>
  /// Gets or sets the database type for this parameter.
  /// </summary>
  /// <value>
  /// The database type for this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The database type for this parameter. This property should
  /// be set to the database type from the <see cref="DbType"/>
  /// enumeration. See <see cref="IDataParameter.DbType"/>.
  /// </para>
  /// <para>
  /// This property is optional. If not specified the ADO.NET provider 
  /// will attempt to infer the type from the value.
  /// </para>
  /// </remarks>
  /// <seealso cref="IDataParameter.DbType" />
  public DbType DbType
  {
    get => _dbType;
    set
    {
      _dbType = value;
      _inferType = false;
    }
  }

  /// <summary>
  /// Gets or sets the precision for this parameter.
  /// </summary>
  /// <value>
  /// The precision for this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The maximum number of digits used to represent the Value.
  /// </para>
  /// <para>
  /// This property is optional. If not specified the ADO.NET provider 
  /// will attempt to infer the precision from the value.
  /// </para>
  /// </remarks>
  /// <seealso cref="IDbDataParameter.Precision" />
  public byte Precision { get; set; }

  /// <summary>
  /// Gets or sets the scale for this parameter.
  /// </summary>
  /// <value>
  /// The scale for this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The number of decimal places to which Value is resolved.
  /// </para>
  /// <para>
  /// This property is optional. If not specified the ADO.NET provider 
  /// will attempt to infer the scale from the value.
  /// </para>
  /// </remarks>
  /// <seealso cref="IDbDataParameter.Scale" />
  public byte Scale { get; set; }

  /// <summary>
  /// Gets or sets the size for this parameter.
  /// </summary>
  /// <value>
  /// The size for this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The maximum size, in bytes, of the data within the column.
  /// </para>
  /// <para>
  /// This property is optional. If not specified the ADO.NET provider 
  /// will attempt to infer the size from the value.
  /// </para>
  /// <para>
  /// For BLOB data types like VARCHAR(max) it may be impossible to infer the value automatically, use -1 as the size in this case.
  /// </para>
  /// <para>
  /// When <see cref="DbType"/> is a string type, a longer value is cut to this many UTF-16 code units,
  /// after escaping, without splitting a surrogate pair.
  /// </para>
  /// </remarks>
  /// <seealso cref="IDbDataParameter.Size" />
  public int Size { get; set; }

  /// <summary>
  /// Gets or sets the <see cref="IRawLayout"/> to use to 
  /// render the logging event into an object for this 
  /// parameter.
  /// </summary>
  /// <value>
  /// The <see cref="IRawLayout"/> used to render the
  /// logging event into an object for this parameter.
  /// </value>
  /// <remarks>
  /// <para>
  /// The <see cref="IRawLayout"/> that renders the value for this
  /// parameter.
  /// </para>
  /// <para>
  /// The <see cref="RawLayoutConverter"/> can be used to adapt
  /// any <see cref="ILayout"/> into a <see cref="IRawLayout"/>
  /// for use in the property.
  /// </para>
  /// </remarks>
  public IRawLayout? Layout { get; set; }

  /// <summary>
  /// Prepare the specified database command object.
  /// </summary>
  /// <param name="command">The command to prepare.</param>
  /// <remarks>
  /// <para>
  /// Prepares the database command object by adding
  /// this parameter to its collection of parameters.
  /// </para>
  /// </remarks>
  public virtual void Prepare(IDbCommand command)
  {
    // Create a new parameter
    IDbDataParameter param = command.EnsureNotNull().CreateParameter();

    // Set the parameter properties
    param.ParameterName = ParameterName;

    if (!_inferType)
    {
      param.DbType = DbType;
    }
    if (Precision != 0)
    {
      param.Precision = Precision;
    }
    if (Scale != 0)
    {
      param.Scale = Scale;
    }
    if (Size != 0)
    {
      param.Size = Size;
    }

    // Add the parameter to the collection of params
    command.Parameters.Add(param);
  }

  /// <summary>
  /// Renders the logging event and set the parameter value in the command.
  /// </summary>
  /// <param name="command">The command containing the parameter.</param>
  /// <param name="loggingEvent">The event to be rendered.</param>
  /// <remarks>
  /// <para>
  /// Renders the logging event using this parameters layout
  /// object. Sets the value of the parameter on the command object.
  /// </para>
  /// </remarks>
  public virtual void FormatValue(IDbCommand command, LoggingEvent loggingEvent)
  {
    // Lookup the parameter
    IDbDataParameter param = command.EnsureNotNull().Parameters[ParameterName.EnsureNotNull()]
      .EnsureIs<IDbDataParameter>();

    // Format the value
    object? formattedValue = Layout?.Format(loggingEvent);

    if (formattedValue is string rendered)
    {
      formattedValue = PrepareText(rendered);
    }

    // If the value is null then convert to a DBNull
    formattedValue ??= DBNull.Value;

    param.Value = formattedValue;
  }

  /// <summary>
  /// Escapes what a database such as PostgreSQL rejects along with the event, then cuts to
  /// <see cref="Size"/>, because a provider cutting inside a surrogate pair loses the event too.
  /// </summary>
  /// <param name="text">The rendered value.</param>
  /// <returns>The value to bind.</returns>
  private string PrepareText(string text)
  {
    text = text.EscapeNulCharacters().EscapeUnpairedSurrogates();

    // A size of -1 means no limit to some providers, and is no length on a non-text type.
    if (Size <= 0 || text.Length <= Size || !IsTextParameter)
    {
      return text;
    }

    return text.Substring(0, char.IsHighSurrogate(text[Size - 1]) ? Size - 1 : Size);
  }

  /// <summary>
  /// Whether the provider treats a string value as text. An inferred parameter reads as
  /// <see cref="DbType.AnsiString"/>, the zero of the enum.
  /// </summary>
  private bool IsTextParameter
    => DbType is DbType.String or DbType.AnsiString or DbType.StringFixedLength or DbType.AnsiStringFixedLength;

  /// <summary>
  /// The database type for this parameter.
  /// </summary>
  private DbType _dbType;

  /// <summary>
  /// Flag to infer type rather than use the DbType
  /// </summary>
  private bool _inferType = true;
}