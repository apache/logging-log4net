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

#if LOG4NET_NET35
extern alias bridge;
#endif

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

using log4net.Tests.Util.Internal;
using log4net.Util;

using Xunit;

#if LOG4NET_NET35
using CancellationToken = bridge::System.Threading.CancellationToken;
#endif

namespace log4net.Tests.Util;

/// <summary>
/// Tests for <see cref="BackgroundSender{T}"/>.
/// </summary>
public class BackgroundSenderTest
{
  /// <summary>How long a test waits for the background thread before calling it a failure.</summary>
  private const int WaitMillis = 30_000;

  private readonly RecordingSink _sink = new();

  private BackgroundSender<int> CreateSender(int capacity, Action<int, CancellationToken> send)
    => new("test", capacity, send, _sink.Report);

  /// <summary>
  /// A queue without room for at least one item cannot work.
  /// </summary>
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void ConstructorRejectsCapacityBelowOne(int capacity)
    => Assert.Throws<ArgumentOutOfRangeException>(() => CreateSender(capacity, (_, _) => { }));

  /// <summary>
  /// One thread delivers, so order is the order the items were queued in.
  /// </summary>
  [Fact]
  public void ItemsAreSentInTheOrderTheyWereQueued()
  {
    const int itemCount = 100;
    using BackgroundSender<int> sender = CreateSender(itemCount, (item, _) => _sink.Send(item));

    for (int i = 0; i < itemCount; i++)
    {
      Assert.True(sender.TryEnqueue(i, WaitMillis));
    }

    Assert.True(sender.Flush(WaitMillis));
    Assert.Equal(Enumerable.Range(0, itemCount).ToArray(), _sink.SentItems);
    Assert.Equal(0, sender.DroppedItemCount);
  }

  /// <summary>
  /// A full queue must not hold the logging call up when the caller allows no wait.
  /// </summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2016:Forward the CancellationToken parameter to methods that take one",
    Justification = "Stands for a sink that does not cooperate with cancellation.")]
  public void AFullQueueDropsInsteadOfBlockingTheCaller()
  {
    using ManualResetEventSlim sendEntered = new(false);
    using ManualResetEventSlim release = new(false);
    using BackgroundSender<int> sender = CreateSender(2, (item, _) =>
    {
      sendEntered.Set();
      release.Wait(WaitMillis);
      _sink.Send(item);
    });

    // Park the only sending thread, so that nothing leaves the queue from here on.
    Assert.True(sender.TryEnqueue(1, WaitMillis));
    Assert.True(sendEntered.Wait(WaitMillis));

    // Fill the two slots, then prove the next one is dropped rather than waited for.
    Assert.True(sender.TryEnqueue(2, WaitMillis));
    Assert.True(sender.TryEnqueue(3, WaitMillis));

    Stopwatch stopwatch = Stopwatch.StartNew();
    Assert.False(sender.TryEnqueue(4, 0));
    stopwatch.Stop();

    Assert.Equal(1, sender.DroppedItemCount);
    Assert.True(stopwatch.ElapsedMilliseconds < WaitMillis);

    release.Set();
    Assert.True(sender.Flush(WaitMillis));
    Assert.Equal(new[] { 1, 2, 3 }, _sink.SentItems);
  }

  /// <summary>
  /// Closing sends what is still queued, rather than discarding it like the popped batch did.
  /// </summary>
  [Fact]
  public void CloseSendsWhatIsStillQueued()
  {
    const int itemCount = 10;
    BackgroundSender<int> sender = CreateSender(itemCount, (item, _) => _sink.Send(item));
    try
    {
      for (int i = 0; i < itemCount; i++)
      {
        Assert.True(sender.TryEnqueue(i, WaitMillis));
      }

      sender.Close(WaitMillis);
      Assert.Equal(itemCount, _sink.SentItems.Length);
      Assert.Equal(0, sender.DroppedItemCount);
    }
    finally
    {
      sender.Dispose();
    }
  }

  /// <summary>
  /// An unresponsive sink must not make closing the appender hang. What is left is dropped,
  /// counted and reported.
  /// </summary>
  [Fact]
  public void CloseGivesUpOnAnUnresponsiveSink()
  {
    const int closeTimeoutMillis = 200;
    using ManualResetEventSlim sendEntered = new(false);
    BackgroundSender<int> sender = CreateSender(5, (item, token) =>
    {
      sendEntered.Set();
      // Answers only when Close runs out of patience and cancels.
      token.WaitHandle!.WaitOne(WaitMillis);
      _sink.Send(item);
    });
    try
    {
      Assert.True(sender.TryEnqueue(1, WaitMillis));
      Assert.True(sendEntered.Wait(WaitMillis));
      Assert.True(sender.TryEnqueue(2, WaitMillis));
      Assert.True(sender.TryEnqueue(3, WaitMillis));

      Stopwatch stopwatch = Stopwatch.StartNew();
      sender.Close(closeTimeoutMillis);
      stopwatch.Stop();

      Assert.True(stopwatch.ElapsedMilliseconds < WaitMillis);
      Assert.Equal(2, sender.DroppedItemCount);
      Assert.NotEmpty(_sink.Reports);
    }
    finally
    {
      sender.Dispose();
    }
  }

  /// <summary>
  /// Once the sender has stopped, queueing fails instead of filling a queue nobody empties.
  /// </summary>
  [Fact]
  public void NothingIsAcceptedAfterClose()
  {
    BackgroundSender<int> sender = CreateSender(5, (item, _) => _sink.Send(item));
    try
    {
      sender.Close(WaitMillis);

      Assert.True(sender.IsFaulted);
      Assert.False(sender.TryEnqueue(1, WaitMillis));
      Assert.False(sender.Flush(WaitMillis));
      Assert.Empty(_sink.SentItems);
    }
    finally
    {
      sender.Dispose();
    }
  }

  /// <summary>
  /// A send that throws costs its own item and nothing else.
  /// </summary>
  [Fact]
  public void AFailedSendDoesNotStopTheOnesAfterIt()
  {
    using BackgroundSender<int> sender = CreateSender(10, (item, _) =>
    {
      if (item == 1)
      {
        throw new InvalidOperationException("simulated send failure");
      }

      _sink.Send(item);
    });

    for (int i = 0; i < 4; i++)
    {
      Assert.True(sender.TryEnqueue(i, WaitMillis));
    }

    Assert.True(sender.Flush(WaitMillis));
    Assert.Equal(new[] { 0, 2, 3 }, _sink.SentItems);
    Assert.Equal(1, sender.DroppedItemCount);

    // A failed send is not queue pressure and must not be reported as such.
    Assert.Contains(_sink.Reports, m => m.IndexOf("Failed to send", StringComparison.Ordinal) >= 0);
    Assert.DoesNotContain(_sink.Reports, m => m.IndexOf("queue is full", StringComparison.Ordinal) >= 0);
  }

  /// <summary>
  /// An error handler that throws must not take the sending thread, and with it the process, down.
  /// </summary>
  [Fact]
  public void AnErrorHandlerThatThrowsDoesNotStopTheSender()
  {
    List<LogLog> internalMessages = [];

    // The sender is disposed inside the wrapped action, because closing it reports the drop
    // total through the same throwing handler.
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter adapter = new(internalMessages);
      using BackgroundSender<int> sender = new("test", 10, (item, _) =>
        {
          if (item == 1)
          {
            throw new InvalidOperationException("simulated send failure");
          }

          _sink.Send(item);
        },
        (_, _) => throw new InvalidOperationException("simulated error handler failure"));

      for (int i = 0; i < 4; i++)
      {
        Assert.True(sender.TryEnqueue(i, WaitMillis));
      }

      Assert.True(sender.Flush(WaitMillis));
      Assert.False(sender.IsFaulted);
    });

    Assert.Equal(new[] { 0, 2, 3 }, _sink.SentItems);
    Assert.NotEmpty(internalMessages);
  }

  /// <summary>
  /// <see cref="BackgroundSender{T}.Dispose"/> closes again, which must not repeat the summary.
  /// </summary>
  [Fact]
  public void CloseThenDisposeReportsTheSummaryOnce()
  {
    BackgroundSender<int> sender = CreateSender(5, (_, _) => throw new InvalidOperationException("simulated send failure"));
    Assert.True(sender.TryEnqueue(1, WaitMillis));

    sender.Close(WaitMillis);
    sender.Dispose();

    Assert.Equal(new[] { "[test] 1 message(s) in total were not sent." }, _sink.CloseSummaries);
  }

  /// <summary>
  /// Disposing without closing first reports the summary too.
  /// </summary>
  [Fact]
  public void DisposeAloneReportsTheSummaryOnce()
  {
    BackgroundSender<int> sender = CreateSender(5, (_, _) => throw new InvalidOperationException("simulated send failure"));
    Assert.True(sender.TryEnqueue(1, WaitMillis));
    Assert.True(sender.Flush(WaitMillis));

    sender.Dispose();

    Assert.Equal(new[] { "[test] 1 message(s) in total were not sent." }, _sink.CloseSummaries);
  }

  /// <summary>
  /// A close with nothing dropped reports nothing, and a drop after it is still reported.
  /// </summary>
  [Fact]
  public void ACloseWithoutLossesLeavesTheSummaryForLater()
  {
    BackgroundSender<int> sender = CreateSender(5, (item, _) => _sink.Send(item));

    sender.Close(WaitMillis);
    Assert.False(sender.TryEnqueue(1, WaitMillis));
    sender.Dispose();

    Assert.Equal(new[] { "[test] 1 message(s) in total were not sent." }, _sink.CloseSummaries);
  }

  /// <summary>
  /// A count that grew after the first summary is reported again.
  /// </summary>
  [Fact]
  public void ACountThatGrewIsReportedAgain()
  {
    BackgroundSender<int> sender = CreateSender(5, (_, _) => throw new InvalidOperationException("simulated send failure"));
    Assert.True(sender.TryEnqueue(1, WaitMillis));

    sender.Close(WaitMillis);
    Assert.False(sender.TryEnqueue(2, WaitMillis));
    sender.Dispose();

    Assert.Equal(new[]
    {
      "[test] 1 message(s) in total were not sent.",
      "[test] 2 message(s) in total were not sent."
    }, _sink.CloseSummaries);
  }

  /// <summary>
  /// After one timed out wait a full queue drops at once, until a send succeeds.
  /// </summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2016:Forward the CancellationToken parameter to methods that take one",
    Justification = "Stands for a sink that does not cooperate with cancellation.")]
  public void AFullQueueWaitsOnceUntilASendSucceeds()
  {
    using ManualResetEventSlim sendEntered = new(false);
    using ManualResetEventSlim release = new(false);
    using BackgroundSender<int> sender = CreateSender(1, (item, _) =>
    {
      sendEntered.Set();
      release.Wait(WaitMillis);
      _sink.Send(item);
    });
    Assert.True(sender.TryEnqueue(1, WaitMillis));
    Assert.True(sendEntered.Wait(WaitMillis));
    Assert.True(sender.TryEnqueue(2, WaitMillis));

    Assert.False(sender.TryEnqueue(3, 1));
    bool isCongestedAfterTheFirstTimeout = sender.GetFieldValue<bool>("_isCongested");
    Stopwatch stopwatch = Stopwatch.StartNew();
    for (int i = 4; i < 14; i++)
    {
      Assert.False(sender.TryEnqueue(i, 1_000));
    }

    stopwatch.Stop();
    bool isCongestedAfterTenMore = sender.GetFieldValue<bool>("_isCongested");
    release.Set();
    Assert.True(sender.Flush(WaitMillis));

    Assert.True(isCongestedAfterTheFirstTimeout);
    Assert.True(isCongestedAfterTenMore);
    // Ten waits of a second each without the flag.
    Assert.True(stopwatch.ElapsedMilliseconds < 5_000);
    Assert.Equal(11, sender.DroppedItemCount);
    Assert.False(sender.GetFieldValue<bool>("_isCongested"));
    Assert.Equal(new[] { 1, 2 }, _sink.SentItems);
  }

  /// <summary>
  /// A send that throws is no sign the sink drains again, so a full queue still drops at once.
  /// </summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2016:Forward the CancellationToken parameter to methods that take one",
    Justification = "Stands for a sink that does not cooperate with cancellation.")]
  public void AFailedSendKeepsTheQueueCongested()
  {
    using ManualResetEventSlim sendEntered = new(false);
    using ManualResetEventSlim release = new(false);
    using BackgroundSender<int> sender = CreateSender(1, (_, _) =>
    {
      sendEntered.Set();
      release.Wait(WaitMillis);
      throw new InvalidOperationException("simulated send failure");
    });
    Assert.True(sender.TryEnqueue(1, WaitMillis));
    Assert.True(sendEntered.Wait(WaitMillis));
    Assert.True(sender.TryEnqueue(2, WaitMillis));
    Assert.False(sender.TryEnqueue(3, 1));

    release.Set();
    Assert.True(sender.Flush(WaitMillis));

    Assert.True(sender.GetFieldValue<bool>("_isCongested"));
    Assert.Equal(3, sender.DroppedItemCount);
  }
}
