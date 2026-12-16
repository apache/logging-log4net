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
using System.Collections;
using System.Threading;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using log4net.Tests.Appender;

using Xunit;

namespace log4net.Tests.Hierarchy;

/// <summary>
/// Used for internal unit testing the <see cref="Logger"/> class.
/// </summary>
/// <remarks>
/// Internal unit test. Uses the xUnit test harness.
/// </remarks>
public sealed class LoggerTest : IDisposable
{
  private Logger? _log;

  // A short message.
  private const string TestLogMessage = "M";

  /// <summary>
  /// Any steps that happen after each test go here
  /// </summary>
  public void Dispose()
  {
    // Regular users should not use the clear method lightly!
    LogManager.GetRepository().ResetConfiguration();
    LogManager.GetRepository().Shutdown();
    ((Repository.Hierarchy.Hierarchy)LogManager.GetRepository()).Clear();
  }

  /// <summary>
  /// Add an appender and see if it can be retrieved.
  /// </summary>
  [Fact]
  public void TestAppender1()
  {
    _log = (Logger)LogManager.GetLogger("test").Logger;
    CountingAppender a1 = new() { Name = "testAppender1" };
    _log.AddAppender(a1);

    IEnumerator enumAppenders = ((IEnumerable)_log.Appenders).GetEnumerator();
    try
    {
      Assert.True(enumAppenders.MoveNext());
      CountingAppender? aHat = (CountingAppender?)enumAppenders.Current;
      Assert.NotNull(aHat);
      Assert.Equal(a1, aHat);
    }
    finally
    {
      if (enumAppenders is IDisposable disposable)
      {
        disposable.Dispose();
      }
    }
  }

  /// <summary>
  /// Add an appender X, Y, remove X and check if Y is the only
  /// remaining appender.
  /// </summary>
  [Fact]
  public void TestAppender2()
  {
    CountingAppender a1 = new() { Name = "testAppender2.1" };
    CountingAppender a2 = new() { Name = "testAppender2.2" };

    _log = (Logger)LogManager.GetLogger("test").Logger;
    _log.AddAppender(a1);
    _log.AddAppender(a2);
    Assert.Equal(2, _log.Appenders.Count);

    CountingAppender? aHat = (CountingAppender?)_log.GetAppender(a1.Name);
    Assert.Equal(a1, aHat);

    aHat = (CountingAppender?)_log.GetAppender(a2.Name);
    Assert.NotNull(aHat);
    Assert.Equal(a2, aHat);

    // By name.
    IAppender? removedAppender = _log.RemoveAppender("testAppender2.1");
    Assert.Same(a1, removedAppender);
    Assert.Single(_log.Appenders);

    IEnumerator enumAppenders = ((IEnumerable)_log.Appenders).GetEnumerator();
    try
    {
      Assert.True(enumAppenders.MoveNext());
      aHat = (CountingAppender?)enumAppenders.Current;
      Assert.NotNull(aHat);
      Assert.Same(a2, aHat);
      Assert.False(enumAppenders.MoveNext());
    }
    finally
    {
      if (enumAppenders is IDisposable disposable)
      {
        disposable.Dispose();
      }
    }

    aHat = (CountingAppender?)_log.GetAppender(a2.Name);
    Assert.NotNull(aHat);
    Assert.Same(a2, aHat);

    // By appender.
    removedAppender = _log.RemoveAppender(a2);
    Assert.Same(a2, removedAppender);
    Assert.Empty(_log.Appenders);

    enumAppenders = ((IEnumerable)_log.Appenders).GetEnumerator();
    try
    {
      Assert.False(enumAppenders.MoveNext());
    }
    finally
    {
      if (enumAppenders is IDisposable disposable)
      {
        disposable.Dispose();
      }
    }
  }

  /// <summary>
  /// Test if logger a.b inherits its appender from a.
  /// </summary>
  [Fact]
  public void TestAdditivity1()
  {
    Logger a = (Logger)LogManager.GetLogger("a").Logger;
    Logger ab = (Logger)LogManager.GetLogger("a.b").Logger;
    CountingAppender ca = new();

    a.AddAppender(ca);
    Assert.NotNull(a.Repository);
    a.Repository.Configured = true;

    Assert.Equal(0, ca.Counter);
    ab.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(1, ca.Counter);
    ab.Log(Level.Info, TestLogMessage, null);
    Assert.Equal(2, ca.Counter);
    ab.Log(Level.Warn, TestLogMessage, null);
    Assert.Equal(3, ca.Counter);
    ab.Log(Level.Error, TestLogMessage, null);
    Assert.Equal(4, ca.Counter);
  }

  /// <summary>
  /// Test multiple additivity.
  /// </summary>
  [Fact]
  public void TestAdditivity2()
  {
    Logger a = (Logger)LogManager.GetLogger("a").Logger;
    Logger ab = (Logger)LogManager.GetLogger("a.b").Logger;
    Logger abc = (Logger)LogManager.GetLogger("a.b.c").Logger;
    Logger x = (Logger)LogManager.GetLogger("x").Logger;

    CountingAppender ca1 = new();
    CountingAppender ca2 = new();

    a.AddAppender(ca1);
    abc.AddAppender(ca2);
    Assert.NotNull(a.Repository);
    a.Repository.Configured = true;

    Assert.Equal(0, ca1.Counter);
    Assert.Equal(0, ca2.Counter);

    ab.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(1, ca1.Counter);
    Assert.Equal(0, ca2.Counter);

    abc.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(2, ca1.Counter);
    Assert.Equal(1, ca2.Counter);

    x.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(2, ca1.Counter);
    Assert.Equal(1, ca2.Counter);
  }

  /// <summary>
  /// Test additivity flag.
  /// </summary>
  [Fact]
  public void TestAdditivity3()
  {
    Logger root = ((Repository.Hierarchy.Hierarchy)LogManager.GetRepository()).Root;
    Logger a = (Logger)LogManager.GetLogger("a").Logger;
    Logger ab = (Logger)LogManager.GetLogger("a.b").Logger;
    Logger abc = (Logger)LogManager.GetLogger("a.b.c").Logger;

    CountingAppender caRoot = new();
    CountingAppender caA = new();
    CountingAppender caAbc = new();

    root.AddAppender(caRoot);
    a.AddAppender(caA);
    abc.AddAppender(caAbc);
    Assert.NotNull(a.Repository);
    a.Repository.Configured = true;

    Assert.Equal(0, caRoot.Counter);
    Assert.Equal(0, caA.Counter);
    Assert.Equal(0, caAbc.Counter);

    ab.Additivity = false;

    a.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(1, caRoot.Counter);
    Assert.Equal(1, caA.Counter);
    Assert.Equal(0, caAbc.Counter);

    ab.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(1, caRoot.Counter);
    Assert.Equal(1, caA.Counter);
    Assert.Equal(0, caAbc.Counter);

    abc.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(1, caRoot.Counter);
    Assert.Equal(1, caA.Counter);
    Assert.Equal(1, caAbc.Counter);
  }

  /// <summary>
  /// Test the ability to disable a level of message
  /// </summary>
  [Fact]
  public void TestDisable1()
  {
    CountingAppender caRoot = new();
    Logger root = ((Repository.Hierarchy.Hierarchy)LogManager.GetRepository()).Root;
    root.AddAppender(caRoot);

    Repository.Hierarchy.Hierarchy h = (Repository.Hierarchy.Hierarchy)LogManager.GetRepository();
    h.Threshold = Level.Info;
    h.Configured = true;

    Assert.Equal(0, caRoot.Counter);

    root.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(0, caRoot.Counter);
    root.Log(Level.Info, TestLogMessage, null);
    Assert.Equal(1, caRoot.Counter);
    root.Log(Level.Warn, TestLogMessage, null);
    Assert.Equal(2, caRoot.Counter);
    root.Log(Level.Warn, TestLogMessage, null);
    Assert.Equal(3, caRoot.Counter);

    h.Threshold = Level.Warn;
    root.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(3, caRoot.Counter);
    root.Log(Level.Info, TestLogMessage, null);
    Assert.Equal(3, caRoot.Counter);
    root.Log(Level.Warn, TestLogMessage, null);
    Assert.Equal(4, caRoot.Counter);
    root.Log(Level.Error, TestLogMessage, null);
    Assert.Equal(5, caRoot.Counter);
    root.Log(Level.Error, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);

    h.Threshold = Level.Off;
    root.Log(Level.Debug, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
    root.Log(Level.Info, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
    root.Log(Level.Warn, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
    root.Log(Level.Error, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
    root.Log(Level.Fatal, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
    root.Log(Level.Fatal, TestLogMessage, null);
    Assert.Equal(6, caRoot.Counter);
  }

  /// <summary>
  /// Tests the Exists method of the Logger class
  /// </summary>
  [Fact]
  public void TestExists()
  {
    ILog a = LogManager.GetLogger("a");
    Assert.NotNull(a);
    ILog aB = LogManager.GetLogger("a.b");
    Assert.NotNull(aB);
    ILog aBc = LogManager.GetLogger("a.b.c");
    Assert.NotNull(aBc);

    ILog? t = LogManager.Exists("xx");
    Assert.Null(t);
    t = LogManager.Exists("a");
    Assert.Same(a, t);
    t = LogManager.Exists("a.b");
    Assert.Same(aB, t);
    t = LogManager.Exists("a.b.c");
    Assert.Same(aBc, t);
  }

  /// <summary>
  /// Tests the chained level for a hierarchy
  /// </summary>
  [Fact]
  public void TestHierarchy1()
  {
    Repository.Hierarchy.Hierarchy h = new() { Root = { Level = Level.Error } };

    Logger a0 = (Logger)h.GetLogger("a");
    Assert.Equal("a", a0.Name);
    Assert.Null(a0.Level);
    Assert.Same(Level.Error, a0.EffectiveLevel);

    Logger a1 = (Logger)h.GetLogger("a");
    Assert.Same(a0, a1);
  }

  /// <summary>
  /// Tests the ReplaceAppenders method to ensure it replaces existing appenders
  /// </summary>
  [Fact]
  public void TestReplaceAppenders()
  {
    Logger log = (Logger)LogManager.GetLogger("ReplaceAppendersTest").Logger;
    CountingAppender a1 = new() { Name = "testAppender1" };
    log.AddAppender(a1);
    Assert.Single(log.Appenders);

    CountingAppender a2 = new() { Name = "testAppender2" };
    log.ReplaceAppenders(new IAppender[] { a2 });
    Assert.Single(log.Appenders);
    Assert.Null(log.GetAppender("testAppender1"));
    Assert.Same(a2, log.GetAppender("testAppender2"));
  }

  /// <summary>
  /// Tests that ReplaceAppenders never leaves the logger in an appender-free state
  /// that could cause silent log event loss during reconfiguration.
  /// A reader thread continuously checks that the appender count never drops to zero
  /// while the writer thread calls ReplaceAppenders.
  /// </summary>
  [Fact]
  public void TestReplaceAppendersIsAtomic()
  {
    Logger log = (Logger)LogManager.GetLogger("ReplaceAppendersAtomicTest").Logger;
    CountingAppender initial = new() { Name = "initial" };
    log.AddAppender(initial);

    bool sawZeroAppenders = false;
    bool stop = false;

    // Reader thread: continuously observe the appender count
    Thread reader = new(() =>
    {
      while (!stop)
      {
        if (log.Appenders.Count == 0)
        {
          sawZeroAppenders = true;
        }
      }
    });
    reader.Start();

    // Writer thread: perform many rapid replacements
    for (int i = 0; i < 1000; i++)
    {
      CountingAppender next = new() { Name = $"appender{i}" };
      log.ReplaceAppenders(new IAppender[] { next });
    }

    stop = true;
    reader.Join();

    Assert.False(sawZeroAppenders,
      "ReplaceAppenders must never leave the logger with zero appenders (atomicity violation)");
  }
}
