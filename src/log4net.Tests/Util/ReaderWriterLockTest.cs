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
using System.Reflection;
using System.Threading;

using log4net.Util;

using NUnit.Framework;

using Log4NetReaderWriterLock = log4net.Util.ReaderWriterLock;

namespace log4net.Tests.Util;

/// <summary>
/// Tests that <see cref="Log4NetReaderWriterLock"/> releases its lock despite a thread interrupt.
/// </summary>
[TestFixture]
public class ReaderWriterLockTest
{
  /// <summary>
  /// An interrupt during <see cref="Log4NetReaderWriterLock.ReleaseReaderLock"/> leaves the read lock released.
  /// </summary>
  [Test]
  public void ReleaseReaderLockSurvivesAnInterrupt()
    => AssertReleasedDespiteInterrupt(l => l.AcquireReaderLock(), l => l.ReleaseReaderLock(), s => s.IsReadLockHeld);

  /// <summary>
  /// An interrupt during <see cref="Log4NetReaderWriterLock.ReleaseWriterLock"/> leaves the write lock released.
  /// </summary>
  [Test]
  public void ReleaseWriterLockSurvivesAnInterrupt()
    => AssertReleasedDespiteInterrupt(l => l.AcquireWriterLock(), l => l.ReleaseWriterLock(), s => s.IsWriteLockHeld);

  /// <summary>
  /// Holds the lock on a worker, contends the internal spin lock the exit needs,
  /// interrupts the worker and releases, then checks the lock is free and the interrupt kept.
  /// </summary>
  private static void AssertReleasedDespiteInterrupt(
    Action<Log4NetReaderWriterLock> acquire,
    Action<Log4NetReaderWriterLock> release,
    Func<ReaderWriterLockSlim, bool> isHeld)
  {
    Log4NetReaderWriterLock rwLock = new();
    ReaderWriterLockSlim slim = rwLock.GetFieldValue<ReaderWriterLockSlim>("_readerWriterLock");
    using ManualResetEventSlim acquired = new();
    using ManualResetEventSlim go = new();
    bool heldAfterRelease = true;
    bool interruptKept = false;
    Exception? failure = null;
    Thread worker = new(() =>
    {
      try
      {
        acquire(rwLock);
        acquired.Set();
        go.Wait(TimeSpan.FromSeconds(10));
        Thread.CurrentThread.Interrupt();
        release(rwLock);
        heldAfterRelease = isHeld(slim);
        try
        {
          Thread.Sleep(0);
        }
        catch (ThreadInterruptedException)
        {
          interruptKept = true;
        }
      }
      catch (Exception e) when (!e.IsFatal())
      {
        failure = e;
      }
    })
    { IsBackground = true };
    worker.Start();
    Assert.That(acquired.Wait(TimeSpan.FromSeconds(10)), Is.True);
    SetSpinLockHeld(slim, true);
    go.Set();
    // the exit spins on the held spin lock; an unfixed release throws and ends the worker here
    worker.Join(TimeSpan.FromMilliseconds(500));
    SetSpinLockHeld(slim, false);
    Assert.That(worker.Join(TimeSpan.FromSeconds(10)), Is.True);
    Assert.That(failure, Is.Null);
    Assert.That(heldAfterRelease, Is.False);
    Assert.That(interruptKept, Is.True);
  }

  /// <summary>
  /// Marks the private spin lock of <see cref="ReaderWriterLockSlim"/> as taken or free.
  /// </summary>
  private static void SetSpinLockHeld(ReaderWriterLockSlim slim, bool held)
  {
    // .NET and .NET Framework 4.8.1 keep a _spinLock struct, .NET Framework 4.8 and earlier an int myLock
    object spinLock;
    try
    {
      spinLock = slim.GetFieldValue<object>("_spinLock");
    }
    catch (InvalidOperationException)
    {
      slim.SetFieldValue("myLock", held ? 1 : 0);
      return;
    }
    FieldInfo isLocked = spinLock.GetType().NonPublicField("_isLocked");
    isLocked.SetValue(spinLock, isLocked.FieldType == typeof(bool) ? held : held ? 1 : 0);
    slim.SetFieldValue("_spinLock", spinLock);
  }
}
