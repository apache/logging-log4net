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
using System.Threading.Tasks;
using System.Linq;

using log4net.Config;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender;
using log4net.Util;

using Xunit;

namespace log4net.Tests.Context;

/// <summary>
/// Used for internal unit testing the <see cref="LogicalThreadContext"/> class.
/// </summary>
/// <remarks>
/// Used for internal unit testing the <see cref="LogicalThreadContext"/> class.
/// </remarks>
public sealed class LogicalThreadContextTest : IDisposable
{
  /// <summary>Cleans up after each test.</summary>
  public void Dispose() => TestUtils.RemovePropertyFromAllContexts();

  [Fact]
  public void TestLogicalThreadPropertiesPatternBasicGetSet()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestLogicalThreadPropertiesPattern");

    log1.Info("TestMessage");
    // Test no logical thread properties value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    LogicalThreadContext.Properties[TestUtils.PropertyKey] = "val1";

    log1.Info("TestMessage");
    // Test logical thread properties value set
    Assert.Equal("val1", stringAppender.GetString());
    stringAppender.Reset();

    LogicalThreadContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    // Test logical thread properties value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public async Task TestLogicalThreadPropertiesPatternAsyncAwait()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestLogicalThreadPropertiesPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    string testValueForCurrentContext = "Outer";
    LogicalThreadContext.Properties[TestUtils.PropertyKey] = testValueForCurrentContext;

    log1.Info("TestMessage");
    // Test logical thread properties value set
    Assert.Equal(testValueForCurrentContext, stringAppender.GetString());
    stringAppender.Reset();

    string[] strings = await Task.WhenAll(Enumerable.Range(0, 10).Select(x => SomeWorkProperties(x.ToString()))).ConfigureAwait(false);

    // strings should be ["00AA0BB0", "01AA1BB1", "02AA2BB2", ...]
    for (int i = 0; i < strings.Length; i++)
    {
      // Test logical thread properties expected sequence
      Assert.Equal(string.Format("{0}{1}AA{1}BB{1}", testValueForCurrentContext, i), strings[i]);
    }

    log1.Info("TestMessage");
    // Test logical thread properties value set
    Assert.Equal(testValueForCurrentContext, stringAppender.GetString());
    stringAppender.Reset();

    LogicalThreadContext.Properties.Remove(TestUtils.PropertyKey);

    log1.Info("TestMessage");
    // Test logical thread properties value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public void TestLogicalThreadStackPattern()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal("val1", stringAppender.GetString());
      stringAppender.Reset();
    }

    log1.Info("TestMessage");
    // Test logical thread stack value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public void TestLogicalThreadStackPattern2()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal("val1", stringAppender.GetString());
      stringAppender.Reset();

      using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val2"))
      {
        log1.Info("TestMessage");
        // Test logical thread stack value pushed 2nd val
        Assert.Equal("val1 val2", stringAppender.GetString());
        stringAppender.Reset();
      }
    }

    log1.Info("TestMessage");
    // Test logical thread stack value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public void TestLogicalThreadStackPatternNullVal()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push(null))
    {
      log1.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
      stringAppender.Reset();
    }

    log1.Info("TestMessage");
    // Test logical thread stack value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public void TestLogicalThreadStackPatternNullVal2()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestThreadStackPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      log1.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal("val1", stringAppender.GetString());
      stringAppender.Reset();

      using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push(null))
      {
        log1.Info("TestMessage");
        // Test logical thread stack value pushed null
        Assert.Equal("val1 ", stringAppender.GetString());
        stringAppender.Reset();
      }
    }

    log1.Info("TestMessage");
    // Test logical thread stack value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  [Fact]
  public async Task TestLogicalThreadStackPatternAsyncAwait()
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log1 = LogManager.GetLogger(rep.Name, "TestLogicalThreadStackPattern");

    log1.Info("TestMessage");
    // Test no logical thread stack value set
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();

    string testValueForCurrentContext = "Outer";
    string[]? strings;
    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push(testValueForCurrentContext))
    {
      log1.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal(testValueForCurrentContext, stringAppender.GetString());
      stringAppender.Reset();

      strings = await Task.WhenAll(Enumerable.Range(0, 10).Select(x => SomeWorkStack(x.ToString()))).ConfigureAwait(false);
    }

    // strings should be ["Outer 0 AOuter 0 AOuter 0Outer 0 BOuter 0 B Outer 0", ...]
    for (int i = 0; i < strings.Length; i++)
    {
      // Test logical thread properties expected sequence
      Assert.Equal(string.Format("{0} {1} A{0} {1} A{0} {1}{0} {1} B{0} {1} B{0} {1}", testValueForCurrentContext, i), strings[i]);
    }

    log1.Info("TestMessage");
    // Test logical thread properties value removed
    Assert.Equal(SystemInfo.NullText, stringAppender.GetString());
    stringAppender.Reset();
  }

  static async Task<string> SomeWorkProperties(string propertyName)
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log = LogManager.GetLogger(rep.Name, "TestLogicalThreadStackPattern");
    log.Info("TestMessage");

    // set a new one
    LogicalThreadContext.Properties[TestUtils.PropertyKey] = propertyName;
    log.Info("TestMessage");

    await MoreWorkProperties(log, "A").ConfigureAwait(false);
    log.Info("TestMessage");
    await MoreWorkProperties(log, "B").ConfigureAwait(false);
    log.Info("TestMessage");
    return stringAppender.GetString();
  }

  static async Task MoreWorkProperties(ILog log, string propertyName)
  {
    LogicalThreadContext.Properties[TestUtils.PropertyKey] = propertyName;
    log.Info("TestMessage");
    await Task.Delay(1).ConfigureAwait(false);
    log.Info("TestMessage");
  }

  private static async Task<string> SomeWorkStack(string stackName)
  {
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%property{" + TestUtils.PropertyKey + "}")
    };

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    BasicConfigurator.Configure(rep, stringAppender);

    ILog log = LogManager.GetLogger(rep.Name, "TestLogicalThreadStackPattern");

    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push(stackName))
    {
      log.Info("TestMessage");
      // Test logical thread stack value set
      Assert.Equal($"Outer {stackName}", stringAppender.GetString());
      stringAppender.Reset();

      await MoreWorkStack(log, "A").ConfigureAwait(false);
      log.Info("TestMessage");
      await MoreWorkStack(log, "B").ConfigureAwait(false);
      log.Info("TestMessage");
    }

    return stringAppender.GetString();
  }

  /// <summary>
  /// A frame disposed after <see cref="LogicalThreadContextStack.Clear"/> must not bring the
  /// cleared frames back.
  /// </summary>
  [Fact]
  public void DisposingAFrameAfterClearKeepsTheStackEmpty()
  {
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1");
    IDisposable inner = LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val2");
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Clear();

    inner.Dispose();

    Assert.Equal(0, LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count);
  }

  /// <summary>
  /// A frame disposed after the stack was popped below its depth must not bring the popped frames back.
  /// </summary>
  [Fact]
  public void DisposingAFrameAfterPoppingBelowItKeepsTheStackEmpty()
  {
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1");
    IDisposable inner = LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val2");
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Pop();
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Pop();

    inner.Dispose();

    Assert.Equal(0, LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count);
  }

  /// <summary>
  /// Disposing a frame trims the stack to the depth of that frame, including frames pushed after it.
  /// </summary>
  [Fact]
  public void DisposingAFrameTrimsTheStackToItsDepth()
  {
    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1"))
    {
      IDisposable inner = LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val2");
      LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val3");

      inner.Dispose();

      Assert.Equal(1, LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count);
    }

    Assert.Equal(0, LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count);
  }

  /// <summary>
  /// A frame disposed in another flow trims that flow only, and does not resurrect its own frames.
  /// </summary>
  [Fact]
  public async Task DisposingAFrameInAnotherFlowDoesNotResurrectIt()
  {
    LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val1");
    IDisposable inner = LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push("val2");

    int countInOtherFlow = await Task.Run(() =>
    {
      LogicalThreadContext.Stacks[TestUtils.PropertyKey].Clear();
      inner.Dispose();
      return LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count;
    }).ConfigureAwait(false);

    Assert.Equal(0, countInOtherFlow);
    // the other flow must not change this one
    Assert.Equal(2, LogicalThreadContext.Stacks[TestUtils.PropertyKey].Count);
  }

  static async Task MoreWorkStack(ILog log, string stackName)
  {
    using (LogicalThreadContext.Stacks[TestUtils.PropertyKey].Push(stackName))
    {
      log.Info("TestMessage");
      await Task.Delay(1).ConfigureAwait(false);
      log.Info("TestMessage");
    }
  }
}