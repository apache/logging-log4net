/*
 *
 * Licensed to the Apache Software Foundation (ASF) under one
 * or more contributor license agreements.  See the NOTICE file
 * distributed with this work for additional information
 * regarding copyright ownership.  The ASF licenses this file
 * to you under the Apache License, Version 2.0 (the
 * "License"); you may not use this file except in compliance
 * with the License.  You may obtain a copy of the License at
 *
 *   http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing,
 * software distributed under the License is distributed on an
 * "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY
 * KIND, either express or implied.  See the License for the
 * specific language governing permissions and limitations
 * under the License.
 *
*/

using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace log4net.Tests.Appender.AdoNet;

[SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Reflection")]
internal sealed class Log4NetConnection : IDbConnection
{
  private bool _isOpen;

  /// <summary>
  /// Initializes a new instance and records it as the <see cref="MostRecentInstance"/>.
  /// </summary>
  public Log4NetConnection() => MostRecentInstance = this;

  /// <inheritdoc/>
  public void Close()
  {
    Operations.Add("Close");
    _isOpen = false;
  }

  /// <inheritdoc/>
  public ConnectionState State => _isOpen ? ConnectionState.Open : ConnectionState.Closed;

#pragma warning disable CS8766 // Nullability of reference types in return type doesn't match implicitly implemented member (possibly because of nullability attributes).
  /// <inheritdoc/>
  public string? ConnectionString { get; set; }
#pragma warning restore CS8766

  /// <inheritdoc/>
  public IDbTransaction BeginTransaction()
  {
    ExecuteOpen("BeginTransaction");
    return new Log4NetTransaction(this);
  }

  /// <inheritdoc/>
  public IDbCommand CreateCommand() => new Log4NetCommand(this);

  /// <inheritdoc/>
  public void Open()
  {
    if (FailOnOpen)
    {
      throw new InvalidOperationException("Simulated failure to open the connection");
    }
    Execute("Open");
    _isOpen = true;
  }

  /// <summary>Records the operation, and loses the connection when <see cref="FailAt"/> or <see cref="CloseAfter"/> say so.</summary>
  internal void Execute(string operation)
  {
    Operations.Add(operation);
    string numbered = $"{operation} {Operations.Count(item => item == operation)}";
    if (FailAt.Contains(numbered))
    {
      _isOpen = false;
      throw new InvalidOperationException($"Simulated loss of the connection in {operation}");
    }
    if (CloseAfter.Contains(numbered))
    {
      _isOpen = false;
    }
  }

  /// <summary>As <see cref="Execute"/>, for an operation that needs an open connection.</summary>
  internal void ExecuteOpen(string operation)
  {
    if (!_isOpen)
    {
      throw new InvalidOperationException($"Simulated {operation} on a closed connection");
    }
    Execute(operation);
  }

  /// <summary>Clears the recorded and the simulated operations.</summary>
  internal static void Reset()
  {
    Operations.Clear();
    FailAt.Clear();
    CloseAfter.Clear();
  }

  /// <summary>The operations of all instances and their commands and transactions, in order.</summary>
  internal static List<string> Operations { get; } = [];

  /// <summary>The operations, counted from 1 such as <c>Insert 3</c>, that throw and lose the connection.</summary>
  internal static HashSet<string> FailAt { get; } = [];

  /// <summary>The operations, counted from 1 such as <c>Insert 3</c>, that succeed and then lose the connection without an exception.</summary>
  internal static HashSet<string> CloseAfter { get; } = [];

  /// <summary>
  /// When set, <see cref="Open"/> throws, simulating a connection that cannot be established.
  /// </summary>
  public static bool FailOnOpen { get; set; }

  /// <summary>
  /// The most recently constructed instance, so that a test can inspect what the appender used.
  /// </summary>
  public static Log4NetConnection? MostRecentInstance { get; private set; }

  /// <inheritdoc/>
  public IDbTransaction BeginTransaction(IsolationLevel il) => throw new NotImplementedException();

  /// <inheritdoc/>
  public void ChangeDatabase(string databaseName) => throw new NotImplementedException();

  /// <inheritdoc/>
  public int ConnectionTimeout => throw new NotImplementedException();

  /// <inheritdoc/>
  public string Database => throw new NotImplementedException();

  /// <inheritdoc/>
  public void Dispose() => throw new NotImplementedException();
}
