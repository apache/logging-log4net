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
using System.IO;
using System.Threading.Tasks;
using log4net.Appender;
using log4net.Core;
using log4net.Tests.Appender.Internal;
using NUnit.Framework;
using PeanutButter.Utils;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests of <see cref="FileAppender.InterProcessLock"/> that do not fit into <see cref="FileAppenderTest"/>.
/// </summary>
[TestFixture]
public sealed class InterProcessLockTest
{
  /// <summary>
  /// The mutex is released before the failed seek is reported, so an error handler that throws cannot keep it.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void AnErrorHandlerThatThrowsDoesNotKeepTheMutex()
  {
    using AutoTempFolder folder = new();
    string file = Path.Combine(folder.Path, "truncated.log");
    File.WriteAllText(file, "not empty at the open" + Environment.NewLine);
    FileAppender appender = TestFileAppenders.CreateAppender(file, new FileAppender.InterProcessLock { LockTimeoutMillis = 200 });
    appender.ErrorHandler = new ThrowingErrorHandler();
    appender.ActivateOptions();
    using (new FileStream(file, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite))
    {
      // As in FileAppenderTest.AFailedSeekReleasesTheInterProcessLock.
    }

    try
    {
      appender.DoAppend(TestFileAppenders.CreateEvent("lost"));
    }
    catch (InvalidOperationException)
    {
      // The exception of the handler. Where it ends is not the subject here.
    }

    FileAppender other = TestFileAppenders.CreateAppender(file, new FileAppender.InterProcessLock { LockTimeoutMillis = 200 });
    other.ActivateOptions();
    // On another thread: the mutex lets its owner in again.
    Task.Run(() => other.DoAppend(TestFileAppenders.CreateEvent("written"))).Wait();
    other.Close();
    // With a handler that throws the close does not reach the stream, and Windows cannot delete the folder.
    appender.ErrorHandler = new RecordingErrorHandler();
    appender.Close();

    Assert.That(TestFileAppenders.ReadWhileOpen(file), Is.EqualTo("written" + Environment.NewLine));
  }

  /// <summary>An error handler that throws what it is given.</summary>
  private sealed class ThrowingErrorHandler : IErrorHandler
  {
    /// <inheritdoc/>
    public void Error(string message) => throw new InvalidOperationException(message);

    /// <inheritdoc/>
    public void Error(string message, Exception e) => throw new InvalidOperationException(message, e);

    /// <inheritdoc/>
    public void Error(string message, Exception? e, ErrorCode errorCode) => throw new InvalidOperationException(message, e);
  }
}
