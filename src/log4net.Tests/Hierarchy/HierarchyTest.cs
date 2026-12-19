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
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Repository;
using log4net.Repository.Hierarchy;
using log4net.Tests.Appender;
using log4net.Util;
using NUnit.Framework;

namespace log4net.Tests.Hierarchy;

[TestFixture]
public class HierarchyTest
{
  [Test]
  public void SetRepositoryPropertiesInConfigFile()
  {
    // LOG4NET-53: Allow repository properties to be set in the config file
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <property>
          <key value="two-plus-two" />
          <value value="4" />
        </property>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);

    Assert.That(rep.Properties["two-plus-two"], Is.EqualTo("4"));
    Assert.That(rep.Properties["one-plus-one"], Is.Null);
  }

  [Test]
  public void AddingMultipleAppenders()
  {
    CountingAppender alpha = new();
    CountingAppender beta = new();

    Repository.Hierarchy.Hierarchy hierarchy = (Repository.Hierarchy.Hierarchy)LogManager.GetRepository();

    hierarchy.Root.AddAppender(alpha);
    hierarchy.Root.AddAppender(beta);
    hierarchy.Configured = true;

    ILog log = LogManager.GetLogger(GetType());
    log.Debug("Hello World");

    Assert.That(alpha.Counter, Is.EqualTo(1));
    Assert.That(beta.Counter, Is.EqualTo(1));
  }

  [Test]
  public void AddingMultipleAppenders2()
  {
    CountingAppender alpha = new();
    CountingAppender beta = new();

    BasicConfigurator.Configure(LogManager.GetRepository(), alpha, beta);

    ILog log = LogManager.GetLogger(GetType());
    log.Debug("Hello World");

    Assert.That(alpha.Counter, Is.EqualTo(1));
    Assert.That(beta.Counter, Is.EqualTo(1));
  }

  [Test]
  // LOG4NET-343
  public void LoggerNameCanConsistOfASingleDot()
  {
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
        <logger name=".">
          <level value="WARN" />
        </logger>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
  }

  [Test]
  public void LoggerNameCanConsistOfASingleNonDot()
  {
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
        <logger name="L">
          <level value="WARN" />
        </logger>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
  }

  [Test]
  public void LoggerNameCanContainSequenceOfDots()
  {
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
        <logger name="L..M">
          <level value="WARN" />
        </logger>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
  }

  /// <summary>
  /// https://github.com/apache/logging-log4net/issues/156
  /// Regression: Creating nested loggers in reverse order fails in 3.0.0-preview.1
  /// </summary>
  [Test]
  public void CreateNestedLoggersInReverseOrder()
  {
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);
    Assert.That(rep.GetLogger("A.B.C").Name, Is.EqualTo("A.B.C"));
    Assert.That(rep.GetLogger("A.B").Name, Is.EqualTo("A.B"));
  }

  /// <summary>
  /// https://github.com/apache/logging-log4net/issues/197
  /// IndexOutOfRangeException when creating child loggers multithreaded
  /// </summary>
  [Test]
  public void CreateChildLoggersMultiThreaded()
  {
    XmlDocument log4NetConfig = new();
    log4NetConfig.LoadXml(
      """
      <log4net>
        <appender name="StringAppender" type="log4net.Tests.Appender.StringAppender, log4net.Tests">
          <layout type="log4net.Layout.SimpleLayout" />
        </appender>
        <root>
          <level value="ALL" />
          <appender-ref ref="StringAppender" />
        </root>
      </log4net>
      """);

    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    XmlConfigurator.Configure(rep, log4NetConfig["log4net"]!);

    Parallel.For(0, 100, i => Assert.That(rep.GetLogger($"A.{i}").Name, Is.EqualTo($"A.{i}")));
  }

  [Test]
  public void GetCurrentLoggers_EmptyHierarchy_ReturnsEmptyArray()
  {
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());

    Assert.That(rep.GetCurrentLoggers(), Is.Empty);
  }

  [Test]
  public void GetCurrentLoggers_ReturnsCreatedLoggers()
  {
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    rep.GetLogger("Foo");
    rep.GetLogger("Bar");

    string[] names = Array.ConvertAll(rep.GetCurrentLoggers(), l => l.Name);
    Assert.That(names, Is.EquivalentTo(new[] { "Foo", "Bar" }));
  }

  [Test]
  public void GetCurrentLoggers_DoesNotIncludeRoot()
  {
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    rep.GetLogger("Foo");

    Assert.That(rep.GetCurrentLoggers(), Has.None.Property(nameof(ILogger.Name)).EqualTo("root"));
  }

  [Test]
  public void GetCurrentLoggers_DoesNotIncludeProvisionNodes()
  {
    // Creating "A.B.C" before "A" and "A.B" causes provision nodes to be inserted for the ancestors.
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());
    rep.GetLogger("A.B.C");

    string[] names = Array.ConvertAll(rep.GetCurrentLoggers(), l => l.Name);
    Assert.That(names, Is.EquivalentTo(new[] { "A.B.C" }));
  }

  /// <summary>The first buffer to close closed the target of the second, which then lost its events.</summary>
  [Test]
  public void AShutdownWritesEveryBufferBeforeItClosesTheSharedTarget()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    MemoryAppender target = new();
    // Root closes its buffer first, and the target with it.
    hierarchy.Root.AddAppender(CreateBuffer(target));
    BufferingForwardingAppender lossy = AttachBuffer(hierarchy, "Billing", target);
    lossy.Lossy = true;
    // Sends what this evaluator picks when it closes, and nothing before.
    lossy.LossyEvaluator = new LevelEvaluator(Level.Info);

    Log(hierarchy, "Audit");
    Log(hierarchy, "Billing");
    hierarchy.Shutdown();

    Assert.That(target.GetEvents().Select(logged => logged.RenderedMessage), Is.EquivalentTo(new[] { "Audit", "Billing" }));
  }

  /// <summary>A buffer can hold events for another buffer: the outer one is sent first.</summary>
  [Test]
  public void AShutdownWritesABufferBehindABufferBeforeItClosesTheSharedTarget()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    MemoryAppender target = new();
    // Root closes its containers in this order, so the target is closed before the inner buffer.
    hierarchy.Root.AddAppender(CreateBuffer(target));
    BufferingForwardingAppender inner = CreateBuffer(target);
    hierarchy.Root.AddAppender(inner);
    AttachBuffer(hierarchy, "Audit", inner);

    Log(hierarchy, "Audit");
    hierarchy.Shutdown();

    Assert.That(target.GetEvents().Select(logged => logged.RenderedMessage), Is.EqualTo(new[] { "Audit" }));
  }

  /// <summary>A buffer that cannot send does not keep the others from being sent.</summary>
  [Test]
  public void AShutdownSendsTheOtherBuffersWhenOneFails()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    MemoryAppender target = new();
    ThrowsOnSend failing = new();
    failing.ActivateOptions();
    hierarchy.Root.AddAppender(failing);
    hierarchy.Root.AddAppender(CreateBuffer(target));

    Log(hierarchy, "root");
    LogLog.ExecuteWithoutEmittingInternalMessages(hierarchy.Shutdown);

    Assert.That(target.GetEvents().Select(logged => logged.RenderedMessage), Is.EqualTo(new[] { "root" }));
  }

  /// <summary>A list of appenders that changes while the shutdown reads it must not keep the appenders open.</summary>
  [Test]
  public void AShutdownClosesTheAppendersWhenAListChangesWhileItIsRead()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new() { Configured = true };
    hierarchy.Root.AddAppender(new ChangesWhileRead());
    hierarchy.Root.AddAppender(CreateBuffer(new MemoryAppender()));

    LogLog.ExecuteWithoutEmittingInternalMessages(hierarchy.Shutdown);

    Assert.That(hierarchy.Root.Appenders, Is.Empty);
  }

  /// <summary>A container whose list of appenders changes while it is read.</summary>
  private sealed class ChangesWhileRead : ForwardingAppender
  {
    /// <inheritdoc/>
    public override AppenderCollection Appenders
      => throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
  }

  /// <summary>A buffering container that fails when it sends its events.</summary>
  private sealed class ThrowsOnSend : BufferingForwardingAppender
  {
    /// <inheritdoc/>
    protected override void SendBuffer(LoggingEvent[] events) => throw new InvalidOperationException("no connection");
  }

  private static BufferingForwardingAppender CreateBuffer(IAppender target)
  {
    BufferingForwardingAppender buffer = new() { BufferSize = 100 };
    buffer.AddAppender(target);
    buffer.ActivateOptions();
    return buffer;
  }

  private static BufferingForwardingAppender AttachBuffer(Repository.Hierarchy.Hierarchy hierarchy, string loggerName, IAppender target)
  {
    Logger logger = (Logger)hierarchy.GetLogger(loggerName);
    logger.Additivity = false;
    BufferingForwardingAppender buffer = CreateBuffer(target);
    logger.AddAppender(buffer);
    return buffer;
  }

  private static void Log(Repository.Hierarchy.Hierarchy hierarchy, string loggerName)
    => hierarchy.GetLogger(loggerName).Log(typeof(HierarchyTest), Level.Info, loggerName, null);
}
