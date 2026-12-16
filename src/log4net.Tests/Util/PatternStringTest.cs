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

#if NET462_OR_GREATER

using System;
using log4net.Util;
using Xunit;
using System.IO;
using System.Reflection;
using System.Configuration;

using PeanutButter.Utils;

namespace log4net.Tests.Util;

public class PatternStringTest : MarshalByRefObject
{
  [Fact]
  public void TestEnvironmentFolderPathPatternConverter()
  {
    string[] specialFolderNames = Enum.GetNames(typeof(Environment.SpecialFolder));

    foreach (string specialFolderName in specialFolderNames)
    {
      string pattern = "%envFolderPath{" + specialFolderName + "}";

      PatternString patternString = new(pattern);

      string evaluatedPattern = patternString.Format();

      Environment.SpecialFolder specialFolder =
          (Environment.SpecialFolder)Enum.Parse(typeof(Environment.SpecialFolder), specialFolderName);

      Assert.Equal(Environment.GetFolderPath(specialFolder), evaluatedPattern);
    }
  }

  [Fact]
  public void TestAppSettingPathConverter()
  {
    const string configurationFileContent = 
      """
      <configuration>
        <appSettings>
          <add key="TestKey" value = "TestValue" />
        </appSettings>
      </configuration>
      """;
    using AutoTempFolder folder = new();
    AppDomain? appDomain = null;
    try
    {
      string configurationFileName = Path.Combine(folder.Path, "app.config");
      File.WriteAllText(configurationFileName, configurationFileContent);
      appDomain = CreateConfiguredDomain("AppSettingsTestDomain", configurationFileName);

      PatternStringTest pst = (PatternStringTest)appDomain.CreateInstanceAndUnwrap(Assembly.GetExecutingAssembly().FullName, this.GetType().FullName);
      string[] values = pst.EvaluateAppSettingsInConfiguredDomain();

      // Expected configuration file to contain a key TestKey with the value TestValue
      Assert.Equal("TestValue", values[0]);
      // Evaluated pattern expected to be identical to appSetting value
      Assert.Equal(values[0], values[1]);
      // Evaluated pattern expected to be "(null)" for non-existent appSettings key
      Assert.Equal("(null)", values[2]);
    }
    finally
    {
      if (appDomain is not null)
      {
        AppDomain.Unload(appDomain);
      }
    }
  }

  /// <summary>
  /// Returns the app setting, its pattern and the pattern of an unknown key. The caller asserts: the
  /// configuration of this domain lacks the binding redirects that xunit needs.
  /// </summary>
  private string[] EvaluateAppSettingsInConfiguredDomain()
  {
    _ = this; // force instance method for AppDomain-Call
    return
    [
      ConfigurationManager.AppSettings["TestKey"],
      new PatternString("%appSetting{TestKey}").Format(),
      new PatternString("%appSetting{UnknownKey}").Format()
    ];
  }

  private static AppDomain CreateConfiguredDomain(string domainName, string configurationFileName)
  {
    AppDomainSetup ads = new()
    {
      ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
      ConfigurationFile = configurationFileName
    };
    return AppDomain.CreateDomain(domainName, null, ads);
  }
}
#endif