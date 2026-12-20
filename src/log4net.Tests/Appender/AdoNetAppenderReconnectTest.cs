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
using System.Data;
using System.Linq;

using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.AdoNet;
using log4net.Tests.Appender.Internal;
using log4net.Util;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>A connection that <see cref="AdoNetAppender"/> loses while it writes a batch.</summary>
[TestFixture]
[NonParallelizable]
public class AdoNetAppenderReconnectTest
{
  private static readonly string[] _oneToFive = ["one", "two", "three", "four", "five"];

  /// <summary>The fake provider keeps its state in statics.</summary>
  [SetUp]
  [TearDown]
  public void ResetFakeProvider() => Log4NetCommand.Reset();

  /// <summary>The rolled back events are written again over one new connection.</summary>
  /// <param name="failAt">The operation that loses the connection.</param>
  [TestCase("Insert 1")]
  [TestCase("Insert 3")]
  [TestCase("Insert 5")]
  [TestCase("Commit 1")]
  [TestCase("Prepare 1")]
  [TestCase("BeginTransaction 1")]
  public void ALostConnectionCostsNoEventWithTransactions(string failAt)
  {
    Log4NetConnection.FailAt.Add(failAt);

    RecordingErrorHandler errorHandler = LogOneToFive(CreateAppender());

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive));
    Assert.That(OpenCount, Is.EqualTo(2));
    Assert.That(errorHandler.Messages, Is.EqualTo(new[] { "Exception while writing to database" }));
  }

  /// <summary>Without transactions only an event that was being inserted is lost.</summary>
  /// <param name="failAt">The operation that loses the connection.</param>
  /// <param name="stored">The events in the database.</param>
  /// <param name="openCount">The number of connections opened.</param>
  [TestCase("Insert 5", "one, two, three, four", 1)]
  [TestCase("Insert 3", "one, two, four, five", 2)]
  [TestCase("Insert 1", "two, three, four, five", 2)]
  [TestCase("Prepare 1", "one, two, three, four, five", 2)]
  public void ALostConnectionCostsTheEventInFlightWithoutTransactions(string failAt, string stored, int openCount)
  {
    AdoNetAppender appender = CreateAppender();
    appender.UseTransactions = false;
    Log4NetConnection.FailAt.Add(failAt);

    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(openCount));
  }

  /// <summary>Without <c>CommandText</c> the rest of the batch is kept as well.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="stored">The events in the database.</param>
  [TestCase(false, "one, two, four, five")]
  [TestCase(true, "one, two, three, four, five")]
  public void ALostConnectionKeepsTheBatchOnTheStatementPath(bool useTransactions, string stored)
  {
    AdoNetAppender appender = CreateAppender();
    appender.CommandText = null;
    appender.Layout = new PatternLayout("%message");
    appender.UseTransactions = useTransactions;
    Log4NetConnection.FailAt.Add("Insert 3");

    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(2));
  }

  /// <summary>A connection lost after the database rejected "three" costs at most the event in flight.</summary>
  /// <param name="failAt">The operation that loses the connection: the rollback, or the second event of the retry.</param>
  /// <param name="stored">The events in the database.</param>
  [TestCase("Insert 5", "one, four, five")]
  [TestCase("Prepare 3", "one, two, four, five")]
  [TestCase("Rollback 1", "one, two, four, five")]
  public void AConnectionLostAfterARejectedEventKeepsTheRest(string failAt, string stored)
  {
    Log4NetCommand.ExceptionTrigger = "three";
    Log4NetConnection.FailAt.Add(failAt);

    LogOneToFive(CreateAppender());

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(2));
  }

  /// <summary>A batch gets one reconnect, and the events it could not write are counted.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="failAgainAt">The operation that loses the connection again, after the third insert lost it.</param>
  /// <param name="stored">The events in the database.</param>
  /// <param name="discarded">The number of events reported as discarded.</param>
  [TestCase(true, "Open 2", "", 5)]
  [TestCase(true, "Insert 5", "one", 3)]
  [TestCase(true, "Prepare 3", "one", 3)]
  [TestCase(false, "Open 2", "one, two", 2)]
  [TestCase(false, "Insert 4", "one, two", 1)]
  [TestCase(false, "Prepare 2", "one, two", 1)]
  public void ABatchReconnectsOnlyOnce(bool useTransactions, string failAgainAt, string stored, int discarded)
  {
    AdoNetAppender appender = CreateAppender();
    appender.UseTransactions = useTransactions;
    Log4NetConnection.FailAt.Add("Insert 3");
    Log4NetConnection.FailAt.Add(failAgainAt);

    RecordingErrorHandler errorHandler = LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(2));
    Assert.That(errorHandler.Messages,
      Has.Member($"The database connection is not open. Logging events discarded: {discarded}."));
    Assert.That(errorHandler.Messages, Has.One.Contains("Logging events discarded"));
  }

  /// <summary>Each batch has its own reconnect.</summary>
  [Test]
  public void TheNextBatchReconnectsAgain()
  {
    AdoNetAppender appender = CreateAppender();

    Log4NetConnection.FailAt.Add("Insert 3");
    Log4NetConnection.FailAt.Add("Insert 11");

    LogOneToFive(appender);
    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive.Concat(_oneToFive)));
    Assert.That(OpenCount, Is.EqualTo(3));
  }

  /// <summary>A reconnect before the batch does not use up the one inside it.</summary>
  [Test]
  public void AReconnectBeforeTheBatchLeavesTheOneInside()
  {
    Log4NetConnection.FailAt.Add("Open 1");
    Log4NetConnection.FailAt.Add("Insert 3");

    LogOneToFive(CreateAppender());

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive));
    Assert.That(OpenCount, Is.EqualTo(3));
  }

  /// <summary>Without <see cref="AdoNetAppender.ReconnectOnError"/> the batch is discarded, but not silently.</summary>
  [Test]
  public void WithoutReconnectOnErrorTheDiscardedEventsAreReported()
  {
    AdoNetAppender appender = CreateAppender();
    appender.ReconnectOnError = false;
    Log4NetConnection.FailAt.Add("Insert 3");

    RecordingErrorHandler errorHandler = LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.Empty);
    Assert.That(OpenCount, Is.EqualTo(1));
    Assert.That(errorHandler.Messages, Is.EqualTo(new[]
    {
      "Exception while writing to database",
      "The database connection is not open. Logging events discarded: 5."
    }));
  }

  /// <summary>A batch that finds no connection is reported as well.</summary>
  /// <param name="reconnectOnError">Whether the appender tries to open one.</param>
  /// <param name="openCount">The number of attempts to open a connection.</param>
  [TestCase(true, 2)]
  [TestCase(false, 1)]
  public void ABatchWithoutAConnectionIsReported(bool reconnectOnError, int openCount)
  {
    AdoNetAppender appender = CreateAppender();
    appender.ReconnectOnError = reconnectOnError;
    Log4NetConnection.FailAt.Add("Open 1");
    Log4NetConnection.FailAt.Add("Open 2");

    RecordingErrorHandler errorHandler = LogOneToFive(appender);

    Assert.That(OpenCount, Is.EqualTo(openCount));
    Assert.That(errorHandler.Messages,
      Has.Member("The database connection is not open. Logging events discarded: 5."));
    Assert.That(errorHandler.Messages, Has.None.EqualTo("Exception while writing to database"));
  }

  /// <summary>The old command and transaction are gone before their connection is replaced.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="expected">The operations up to the second connection.</param>
  [TestCase(false, "Open, Prepare, Insert, DisposeCommand, Close, Open")]
  [TestCase(true, "Open, BeginTransaction, Prepare, Insert, DisposeCommand, DisposeTransaction, Close, Open")]
  public void TheOldCommandIsDisposedBeforeTheReconnect(bool useTransactions, string expected)
  {
    AdoNetAppender appender = CreateAppender();
    appender.UseTransactions = useTransactions;
    Log4NetConnection.FailAt.Add("Insert 1");

    LogOneToFive(appender);

    string[] operations = Split(expected);
    Assert.That(Log4NetConnection.Operations.Take(operations.Length), Is.EqualTo(operations));
  }

  /// <summary>A command that fails in <c>Dispose</c> on the lost connection does not keep the rest of the batch from its retry.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="hasCommandText">Whether the appender has a <c>CommandText</c>, or takes the statement from its layout.</param>
  /// <param name="stored">The events in the database.</param>
  [TestCase(false, true, "one, two, four, five")]
  [TestCase(true, true, "one, two, three, four, five")]
  [TestCase(false, false, "one, two, four, five")]
  public void ACommandThatFailsInDisposeKeepsTheRetry(bool useTransactions, bool hasCommandText, string stored)
  {
    AdoNetAppender appender = CreateAppender();
    appender.UseTransactions = useTransactions;
    if (!hasCommandText)
    {
      appender.CommandText = null;
      appender.Layout = new PatternLayout("%message");
    }

    Log4NetConnection.FailAt.Add("Insert 3");
    Log4NetConnection.FailAt.Add("DisposeCommand 1");

    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(2));
  }

  /// <summary>A transaction that fails in <c>Dispose</c> after its commit is not written again.</summary>
  [Test]
  public void ACommittedBatchIsNotWrittenAgain()
  {
    Log4NetConnection.FailAt.Add("DisposeTransaction 1");

    LogOneToFive(CreateAppender());

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive));
  }

  /// <summary>A rolled back transaction that fails in <c>Dispose</c> does not keep the batch from its retry.</summary>
  [Test]
  public void ATransactionThatFailsInDisposeKeepsTheRetry()
  {
    Log4NetConnection.FailAt.Add("Insert 3");
    Log4NetConnection.FailAt.Add("DisposeTransaction 1");

    RecordingErrorHandler errorHandler = LogOneToFive(CreateAppender());

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive));
    Assert.That(OpenCount, Is.EqualTo(2));
    Assert.That(errorHandler.Messages, Is.EqualTo(new[] { "Exception while writing to database" }));
  }

  /// <summary>Rejected content on an open connection neither reconnects nor changes the five failures in a row.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="attempts">The inserts attempted: one in the transaction and five after it, or every event once.</param>
  [TestCase(true, 6)]
  [TestCase(false, 10)]
  public void RejectedEventsDoNotReconnect(bool useTransactions, int attempts)
  {
    AdoNetAppender appender = CreateAppender();
    appender.UseTransactions = useTransactions;
    Log4NetCommand.ExceptionTrigger = "";

    Log(appender, [.. _oneToFive, .. _oneToFive]);

    Assert.That(Log4NetCommand.AttemptCount, Is.EqualTo(attempts));
    Assert.That(OpenCount, Is.EqualTo(1));
  }

  /// <summary>A connection that is gone after an insert succeeded, without an exception, costs no event.</summary>
  /// <param name="useTransactions">Whether the batch is one transaction.</param>
  /// <param name="isInPortions">Whether a subclass writes the batch in portions.</param>
  [TestCase(false, false)]
  [TestCase(true, false)]
  [TestCase(true, true)]
  public void AConnectionClosedAfterAnInsertCostsNoEvent(bool useTransactions, bool isInPortions)
  {
    AdoNetAppender appender = isInPortions ? Configure(new PortionAppender()) : CreateAppender();
    appender.UseTransactions = useTransactions;
    Log4NetConnection.CloseAfter.Add("Insert 3");

    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(_oneToFive));
    Assert.That(OpenCount, Is.EqualTo(2));
  }

  /// <summary>A subclass that writes in portions shares the one reconnect between them.</summary>
  /// <param name="isReconnectFailing">Whether the reconnect fails too.</param>
  /// <param name="stored">The events in the database.</param>
  [TestCase(true, "one, two")]
  [TestCase(false, "one, two, four, five")]
  public void PortionsShareTheReconnect(bool isReconnectFailing, string stored)
  {
    AdoNetAppender appender = Configure(new PortionAppender());
    appender.UseTransactions = false;
    Log4NetConnection.FailAt.Add("Insert 3");
    if (isReconnectFailing)
    {
      Log4NetConnection.FailAt.Add("Open 2");
    }

    LogOneToFive(appender);

    Assert.That(Log4NetCommand.StoredPayloads, Is.EqualTo(Split(stored)));
    Assert.That(OpenCount, Is.EqualTo(2));
  }

  private static int OpenCount => Log4NetConnection.Operations.Count(operation => operation == "Open");

  private static string[] Split(string list) => list.EnsureNotNull().Split([", "], StringSplitOptions.RemoveEmptyEntries);

  private static AdoNetAppender CreateAppender() => Configure(new AdoNetAppender());

  private static AdoNetAppender Configure(AdoNetAppender appender)
  {
    appender.ConnectionType = typeof(Log4NetConnection).AssemblyQualifiedName!;
    appender.BufferSize = 100;
    appender.ReconnectOnError = true;
    appender.CommandText = "INSERT INTO Log ([Message]) VALUES (@message)";
    appender.AddParameter(new()
    {
      ParameterName = "@message",
      DbType = DbType.String,
      Layout = new Layout2RawLayoutAdapter(new PatternLayout("%message"))
    });
    return appender;
  }

  private static RecordingErrorHandler LogOneToFive(AdoNetAppender appender) => Log(appender, _oneToFive);

  /// <summary>Logs the messages as one batch, activating the appender with the first one.</summary>
  private static RecordingErrorHandler Log(AdoNetAppender appender, string[] messages)
  {
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      if (string.IsNullOrEmpty(appender.Name))
      {
        appender.Name = Guid.NewGuid().ToString();
        appender.ActivateOptions();
        BasicConfigurator.Configure(LogManager.CreateRepository(appender.Name), appender);
      }

      ILog log = LogManager.GetLogger(appender.Name, nameof(AdoNetAppenderReconnectTest));
      foreach (string message in messages)
      {
        log.Debug(message);
      }

      appender.Flush();
    });
    return errorHandler;
  }

  /// <summary>Hands each event to the base class on its own.</summary>
  private sealed class PortionAppender : AdoNetAppender
  {
    /// <inheritdoc/>
    protected override void SendBuffer(IDbTransaction? dbTran, LoggingEvent[] events)
    {
      foreach (LoggingEvent loggingEvent in events)
      {
        base.SendBuffer(dbTran, [loggingEvent]);
      }
    }
  }
}
