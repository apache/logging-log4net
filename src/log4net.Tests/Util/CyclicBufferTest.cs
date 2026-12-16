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

using log4net.Core;
using log4net.Util;

using Xunit;

namespace log4net.Tests.Util;

/// <summary>
/// Used for internal unit testing the <see cref="CyclicBuffer"/> class.
/// </summary>
public class CyclicBufferTest
{
  [Fact]
  public void TestConstructorSize0()
    => Assert.Throws<ArgumentOutOfRangeException>(() => new CyclicBuffer(0));

  [Fact]
  public void TestSize1()
  {
    CyclicBuffer cb = new(1);

    // Empty Buffer should have length 0
    Assert.Equal(0, cb.Length);
    // Buffer should have max size 1
    Assert.Equal(1, cb.MaxSize);

    LoggingEvent event1 = new(null, null, null, null, null, null);
    LoggingEvent event2 = new(null, null, null, null, null, null);

    LoggingEvent? discardedEvent = cb.Append(event1);

    // No event should be discarded until the buffer is full
    Assert.Null(discardedEvent);
    // Buffer should have length 1
    Assert.Equal(1, cb.Length);
    // Buffer should still have max size 1
    Assert.Equal(1, cb.MaxSize);

    discardedEvent = cb.Append(event2);

    // Expect event1 to now be discarded
    Assert.Same(event1, discardedEvent);
    // Buffer should still have length 1
    Assert.Equal(1, cb.Length);
    // Buffer should really still have max size 1
    Assert.Equal(1, cb.MaxSize);

    LoggingEvent[] discardedEvents = cb.PopAll();

    // Popped events length should be 1
    Assert.Single(discardedEvents);
    // Expect event2 to now be popped
    Assert.Same(event2, discardedEvents[0]);
    // Buffer should be back to length 0
    Assert.Equal(0, cb.Length);
    // Buffer should really really still have max size 1
    Assert.Equal(1, cb.MaxSize);
  }

  [Fact]
  public void TestSize2()
  {
    CyclicBuffer cb = new(2);

    // Empty Buffer should have length 0
    Assert.Equal(0, cb.Length);
    // Buffer should have max size 2
    Assert.Equal(2, cb.MaxSize);

    LoggingEvent event1 = new(null, null, null, null, null, null);
    LoggingEvent event2 = new(null, null, null, null, null, null);
    LoggingEvent event3 = new(null, null, null, null, null, null);

    LoggingEvent? discardedEvent;

    discardedEvent = cb.Append(event1);
    // No event should be discarded after append 1
    Assert.Null(discardedEvent);
    discardedEvent = cb.Append(event2);
    // No event should be discarded after append 2
    Assert.Null(discardedEvent);

    discardedEvent = cb.Append(event3);
    // Expect event1 to now be discarded
    Assert.Same(event1, discardedEvent);

    discardedEvent = cb.PopOldest();
    // Expect event2 to now be discarded
    Assert.Same(event2, discardedEvent);

    LoggingEvent[] discardedEvents = cb.PopAll();

    // Popped events length should be 1
    Assert.Single(discardedEvents);
    // Expect event3 to now be popped
    Assert.Same(event3, discardedEvents[0]);
    // Buffer should be back to length 0
    Assert.Equal(0, cb.Length);
    // Buffer should really really still have max size 2
    Assert.Equal(2, cb.MaxSize);
  }
}