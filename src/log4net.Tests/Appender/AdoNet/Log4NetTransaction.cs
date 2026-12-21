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

namespace log4net.Tests.Appender.AdoNet;

internal sealed class Log4NetTransaction(Log4NetConnection owner) : IDbTransaction
{
  /// <summary>The payloads that <see cref="Commit"/> stores.</summary>
  internal List<string> PendingPayloads { get; } = [];

  /// <inheritdoc/>
  public void Commit()
  {
    owner.ExecuteOpen("Commit");
    Log4NetCommand.StoredPayloads.AddRange(PendingPayloads);
  }

  /// <inheritdoc/>
  public void Rollback() => owner.ExecuteOpen("Rollback");

  /// <inheritdoc/>
  public IDbConnection Connection => throw new NotImplementedException();

  /// <inheritdoc/>
  public IsolationLevel IsolationLevel => throw new NotImplementedException();

  /// <inheritdoc/>
  public void Dispose() => owner.Execute("DisposeTransaction");
}
