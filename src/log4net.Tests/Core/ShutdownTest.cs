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
using System.Linq;
using System.Xml;

using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository;
using log4net.Tests.Appender;

using NUnit.Framework;

namespace log4net.Tests.Core;

/// <summary>
/// Tests shutting log4net down.
/// </summary>
[TestFixture]
public class ShutdownTest
{
  /// <summary>
  /// Test that a repository can be shutdown and reconfigured
  /// </summary>
  [Test]
  public void TestShutdownAndReconfigure()
  {
    // Create unique repository
    ILoggerRepository rep = LogManager.CreateRepository(Guid.NewGuid().ToString());

    // Create appender and configure repos
    StringAppender stringAppender = new()
    {
      Layout = new PatternLayout("%m")
    };
    BasicConfigurator.Configure(rep, stringAppender);

    // Get logger from repos
    ILog log1 = LogManager.GetLogger(rep.Name, "logger1");

    log1.Info("TestMessage1");
    Assert.That(stringAppender.GetString(), Is.EqualTo("TestMessage1"), "Test logging configured");
    stringAppender.Reset();

    rep.Shutdown();

    log1.Info("TestMessage2");
    Assert.That(stringAppender.GetString(), Is.EqualTo(""), "Test not logging while shutdown");
    stringAppender.Reset();

    // Create new appender and configure
    stringAppender = new StringAppender
    {
      Layout = new PatternLayout("%m")
    };
    BasicConfigurator.Configure(rep, stringAppender);

    log1.Info("TestMessage3");
    Assert.That(stringAppender.GetString(), Is.EqualTo("TestMessage3"), "Test logging re-configured");
    stringAppender.Reset();
  }

  /// <summary>
  /// LogManager.Shutdown removed the exit handler and nothing registered it again, so a later
  /// configuration lost what its appenders held at exit.
  /// </summary>
  [TestCase(true)]
  [TestCase(false)]
  public void TheExitHandlerIsBackWhenARepositoryIsConfiguredAfterShutdown(bool isXml)
  {
    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());

    LogManager.Shutdown();
    int[] afterShutdown = CountExitHandlers();
    Configure(repository, isXml);
    Configure(repository, isXml);
    int[] afterConfigure = CountExitHandlers();
    repository.Shutdown();

    Assert.That(afterShutdown, Is.EqualTo(new[] { 0, 0 }));
    Assert.That(afterConfigure, Is.EqualTo(new[] { 1, 1 }));
  }

  private static void Configure(ILoggerRepository repository, bool isXml)
  {
    if (isXml)
    {
      XmlDocument document = new();
      document.LoadXml("<log4net><root><level value=\"INFO\" /></root></log4net>");
      XmlConfigurator.Configure(repository, document.DocumentElement!);
    }
    else
    {
      BasicConfigurator.Configure(repository, new StringAppender { Layout = new PatternLayout("%m") });
    }
  }

  /// <summary>How many handlers of log4net the runtime holds for the process exit and for the unload.</summary>
  private static int[] CountExitHandlers()
  {
    // No public member reads them: the first name is the field on .NET, the second one on .NET Framework.
    return [Count("ProcessExit", "_processExit"), Count("DomainUnload", "_domainUnload")];

    static int Count(string field, string frameworkField)
      => (AppDomain.CurrentDomain.GetFieldValueOrDefault<Delegate>(field)
          ?? AppDomain.CurrentDomain.GetFieldValueOrDefault<Delegate>(frameworkField))
        ?.GetInvocationList().Count(handler => handler.Method.DeclaringType == typeof(LoggerManager)) ?? 0;
  }
}