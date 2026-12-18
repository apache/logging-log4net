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
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using log4net.Config;
using log4net.Core;
using log4net.Repository;
using log4net.Util;
using NUnit.Framework;
using PeanutButter.Utils;

namespace log4net.Tests.Config;

/// <summary>
/// Tests the reload of a watched configuration file.
/// </summary>
[TestFixture]
public sealed class XmlConfiguratorWatchTest
{
  /// <summary>Fails every configuration after the first.</summary>
  private sealed class FailsOnReload : Repository.Hierarchy.Hierarchy, IXmlRepositoryConfigurator
  {
    private int _calls;

    void IXmlRepositoryConfigurator.Configure(XmlElement element)
    {
      if (Interlocked.Increment(ref _calls) > 1)
      {
        throw new InvalidOperationException("reload failed");
      }
    }
  }

  /// <summary>The timer callback let every exception of a reload through, which ended the process.</summary>
  [Test]
  public void AFailedReloadStaysInsideTheTimerCallback()
  {
    using AutoTempFolder folder = new();
    FileInfo configFile = new(Path.Combine(folder.Path, "log.config"));
    WriteRootLevel(configFile, Level.Warn);
    FailsOnReload repository = new();
    XmlConfigurator.Configure(repository, configFile);

    List<LogLog> messages = [];
    using IDisposable handler = typeof(XmlConfigurator).NonPublicNestedType("ConfigureAndWatchHandler")
      .Construct<IDisposable>([repository, configFile]);
    using (new LogLog.LogReceivedAdapter(messages))
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(
        () => Assert.That(() => handler.Invoke("OnWatchedFileChange", [null]), Throws.Nothing));
    }

    Assert.That(messages.Select(message => message.Exception?.Message), Does.Contain("reload failed"));
  }

  /// <summary>Writes a configuration that sets the level of the root logger and nothing else.</summary>
  private static void WriteRootLevel(FileInfo configFile, Level level)
    => File.WriteAllText(configFile.FullName, $"""
      <log4net>
        <root>
          <level value="{level.Name}" />
        </root>
      </log4net>
      """);
}
