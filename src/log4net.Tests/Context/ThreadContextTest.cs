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
using System.Globalization;
using System.Linq;
using System.Threading;
using log4net.Config;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender;
using log4net.Util;
using NUnit.Framework;

namespace log4net.Tests.Context;

/// <summary>
/// Used for internal unit testing the <see cref="ThreadContext"/> class.
/// </summary>
[TestFixture]
public class ThreadContextTest
{
  [TearDown]
  public void TearDown()
  {
    TestUtils.RemovePropertyFromAllContexts();
  }

  [Test]
  public void TestThreadPropertiesPattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadProperiesPattern");

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread properties value set");
    stringAppender.Reset();

    ThreadContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test thread properties value set");
    stringAppender.Reset();

    ThreadContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread properties value removed");
    stringAppender.Reset();
  }

  [Test]
  public void TestThreadStackPattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread stack value set");
    stringAppender.Reset();

    using (ThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test thread stack value set");
      stringAppender.Reset();
    }

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread stack value removed");
    stringAppender.Reset();
  }

  [Test]
  public void TestThreadStackPattern2()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread stack value set");
    stringAppender.Reset();

    using (ThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test thread stack value set");
      stringAppender.Reset();

      using (ThreadContext.Stacks[TestUtils.PropertyKey].Push("val2"))
      {
        log1.Info("TestMessage");
        Assert.That(stringAppender.GetString(), Is.EqualTo("val1 val2"), "Test thread stack value pushed 2nd val");
        stringAppender.Reset();
      }
    }

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread stack value removed");
    stringAppender.Reset();
  }

  [Test]
  public void TestThreadStackPatternNullVal()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread stack value set");
    stringAppender.Reset();

    using (ThreadContext.Stacks[TestUtils.PropertyKey].Push(null))
    {
      log1.Info("TestMessage");
      Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread stack value set");
      stringAppender.Reset();
    }

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread stack value removed");
    stringAppender.Reset();
  }

  [Test]
  public void TestThreadStackPatternNullVal2()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test no thread stack value set");
    stringAppender.Reset();

    using (ThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      Assert.That(stringAppender.GetString(), Is.EqualTo("val1"), "Test thread stack value set");
      stringAppender.Reset();

      using (ThreadContext.Stacks[TestUtils.PropertyKey].Push(null))
      {
        log1.Info("TestMessage");
        Assert.That(stringAppender.GetString(), Is.EqualTo("val1 "), "Test thread stack value pushed null");
        stringAppender.Reset();
      }
    }

    log1.Info("TestMessage");
    Assert.That(stringAppender.GetString(), Is.EqualTo(SystemInfo.NullText), "Test thread stack value removed");
    stringAppender.Reset();
  }

  /// <summary>
  /// The depth of a stack is not limited, so its text is built without a call per frame, and one
  /// read does not keep a text per frame.
  /// </summary>
  [Test]
  public void DeepStackIsRenderedInALoop()
  {
    const int depth = 10_000;
    int count = 0;
    string? rendered = null;
    long allocated = 0;
    Thread thread = new(() =>
    {
      ThreadContextStack stack = ThreadContext.Stacks[TestUtils.PropertyKey];
      for (int i = 0; i < depth; i++)
      {
        stack.Push("x");
      }
      count = stack.Count;
#if NET8_0_OR_GREATER
      long before = GC.GetAllocatedBytesForCurrentThread();
      rendered = stack.ToString();
      allocated = GC.GetAllocatedBytesForCurrentThread() - before;
#else
      rendered = stack.ToString();
#endif
    }, 256 * 1024);
    thread.Start();
    thread.Join();

    Assert.That(count, Is.EqualTo(depth));
    Assert.That(rendered, Is.EqualTo("x" + string.Concat(Enumerable.Repeat(" x", depth - 1))));
    Assert.That(allocated, Is.LessThan(10_000_000), "a text per frame takes 200 MB");
  }

  /// <summary>
  /// Pin: frames that were pushed without a read give their own text while the stack is popped,
  /// and a null message is an empty part.
  /// </summary>
  [Test]
  public void EachFrameGivesItsOwnTextWhileTheStackIsPopped()
  {
    ThreadContextStack stack = ThreadContext.Stacks[TestUtils.PropertyKey];
    stack.Push(null);
    stack.Push("a");
    stack.Push(null);
    stack.Push("bc");
    stack.Push(null);

    List<string?> texts = [];
    while (stack.Count > 0)
    {
      texts.Add(stack.ToString());
      stack.Pop();
    }

    Assert.That(texts, Is.EqualTo((string?[])[" a  bc ", " a  bc", " a ", " a", null]));
    Assert.That(stack.ToString(), Is.Null);
  }

  /// <summary>
  /// Pin: a frame pushed after a read and a pop continues the text of the frame below it, not the
  /// text that was read before.
  /// </summary>
  [Test]
  public void PushAfterPopContinuesTheRemainingFrames()
  {
    ThreadContextStack stack = ThreadContext.Stacks[TestUtils.PropertyKey];
    stack.Push("a");
    stack.Push("b");
    stack.Push("c");
    stack.Push("d");
    Assert.That(stack.ToString(), Is.EqualTo("a b c d"));

    stack.Pop();
    stack.Pop();
    stack.Push("e");
    Assert.That(stack.ToString(), Is.EqualTo("a b e"));

    stack.Push("f");
    stack.Push("g");
    Assert.That(stack.ToString(), Is.EqualTo("a b e f g"));

    stack.Pop();
    stack.Push("h");
    stack.Push("i");
    Assert.That(stack.ToString(), Is.EqualTo("a b e f h i"));

    stack.Clear();
    Assert.That(stack.ToString(), Is.Null);
    stack.Push("h");
    Assert.That(stack.ToString(), Is.EqualTo("h"));
  }

  [Test]
  public void TestBackgroundThreadContextProperty()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{DateTimeTodayToString}")
    };

    string testBackgroundThreadContextPropertyRepository =
      "TestBackgroundThreadContextPropertyRepository" + Guid.NewGuid();
    ILoggerRepository rep = LogManager.CreateRepository(testBackgroundThreadContextPropertyRepository);
    BasicConfigurator.Configure(rep, stringAppender);

    Thread thread = new(ExecuteBackgroundThread);
    thread.Start(testBackgroundThreadContextPropertyRepository);

    Thread.CurrentThread.Join(2000);
  }

  private static void ExecuteBackgroundThread(object? context)
  {
    string testBackgroundThreadContextPropertyRepository = (string)context!;
    ILog log = LogManager.GetLogger(testBackgroundThreadContextPropertyRepository, "ExecuteBackGroundThread");
    ThreadContext.Properties["DateTimeTodayToString"] = DateTime.Today.ToString(CultureInfo.InvariantCulture);

    log.Info("TestMessage");

    var hierarchyLoggingRepository = (Repository.Hierarchy.Hierarchy?)log.Logger.Repository;
    StringAppender stringAppender = (StringAppender)hierarchyLoggingRepository!.Root.Appenders[0];
    Assert.That(stringAppender.GetString(), Is.EqualTo(DateTime.Today.ToString(CultureInfo.InvariantCulture)));
  }

  [Test]
  public void PropertiesShouldBeThreadSafe()
  {
    // Arrange
    var threads = new List<Thread>();
    var flags = new List<FlagContainer>();

    // Act
    for (var i = 0; i < Math.Max(64, 4 * Environment.ProcessorCount); i++)
    {
      var t = new Thread(SpinAndCheck);
      var flag = new FlagContainer();
      t.Start(flag);
      flags.Add(flag);
      threads.Add(t);
    }

    foreach (var t in threads)
    {
      t.Join();
    }

    Assert.That(flags.All(o => !o.Flag));
  }

  public class FlagContainer
  {
    public bool Flag { get; set; }
  }

  private void SpinAndCheck(object? obj)
  {
    var container = (FlagContainer)obj!;
    var threadid = Thread.CurrentThread.ManagedThreadId;
    for (var i = 0; i < 100000; i++)
    {
      ThreadContext.Properties["threadid"] = threadid;
      Thread.Sleep(0);
      if ((int?)ThreadContext.Properties["threadid"] != threadid)
      {
        container.Flag = true;
        break;
      }
    }
  }
}