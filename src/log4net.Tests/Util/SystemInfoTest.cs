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

using log4net.Util;

using Xunit;

using PeanutButter.Utils;

using System.Configuration;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;

namespace log4net.Tests.Util;

/// <summary>
/// Used for internal unit testing the <see cref="SystemInfo"/> class.
/// </summary>
public class SystemInfoTest
{

  /// <summary>
  /// It's "does not throw not supported exception" NOT
  /// "returns 'Dynamic Assembly' string for dynamic assemblies" by purpose.
  /// <see cref="Assembly.GetCallingAssembly"/> can be JITted and inlined in different release configurations,
  /// thus we cannot determine what the exact result of this test will be.
  /// In 'Debug' GetCallingAssembly should return dynamic assembly named: 'Anonymously Hosted DynamicMethods Assembly'
  /// whereas in 'Release' this will be inlined and the result will be something like 'X:\Y\Z\log4net.Tests.dll'.
  /// Therefore simple check against dynamic assembly
  /// in <see cref="SystemInfo.AssemblyLocationInfo"/> to avoid <see cref="NotSupportedException"/> 'Debug' release.
  /// </summary>
  [Fact]
  public void TestAssemblyLocationInfoDoesNotThrowNotSupportedExceptionForDynamicAssembly()
  {
    var systemInfoAssemblyLocationMethod = GetAssemblyLocationInfoMethodCall();

    Assert.Null(Record.Exception(() => systemInfoAssemblyLocationMethod()));
  }

  private static Func<string> GetAssemblyLocationInfoMethodCall()
  {
    var method = typeof(SystemInfoTest).GetMethod(nameof(TestAssemblyLocationInfoMethod), []);
    var methodCall = Expression.Call(null, method!, []);
    return Expression.Lambda<Func<string>>(methodCall, []).Compile();
  }

  [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "xUnit1013:Public method should be marked as test",
    Justification = "Reflection")]
  public static string TestAssemblyLocationInfoMethod()
    => SystemInfo.AssemblyLocationInfo(Assembly.GetCallingAssembly());

  [Fact]
  public void TestGetTypeFromStringFullyQualified()
  {
    Type? t = GetTypeFromString("log4net.Tests.Util.SystemInfoTest,log4net.Tests", false, false);
    // Test explicit case sensitive type load
    Assert.Same(typeof(SystemInfoTest), t);

    t = GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST,log4net.Tests", false, true);
    // Test explicit case in-sensitive type load caps
    Assert.Same(typeof(SystemInfoTest), t);

    t = GetTypeFromString("log4net.tests.util.systeminfotest,log4net.Tests", false, true);
    // Test explicit case in-sensitive type load lower
    Assert.Same(typeof(SystemInfoTest), t);
  }

  [PlatformFact(TestPlatforms.Windows)]
  public void TestGetTypeFromStringCaseInsensitiveOnAssemblyName()
  {
    Type? t = GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST,LOG4NET.TESTS", false, true);
    // Test explicit case in-sensitive type load caps
    Assert.Same(typeof(SystemInfoTest), t);

    t = GetTypeFromString("log4net.tests.util.systeminfotest,log4net.tests", false, true);
    // Test explicit case in-sensitive type load lower
    Assert.Same(typeof(SystemInfoTest), t);
  }

  [Fact]
  public void TestGetTypeFromStringRelative()
  {
    Type? t = GetTypeFromString("log4net.Tests.Util.SystemInfoTest", false, false);
    // Test explicit case sensitive type load
    Assert.Same(typeof(SystemInfoTest), t);

    t = GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST", false, true);
    // Test explicit case in-sensitive type load caps
    Assert.Same(typeof(SystemInfoTest), t);

    t = GetTypeFromString("log4net.tests.util.systeminfotest", false, true);
    // Test explicit case in-sensitive type load lower
    Assert.Same(typeof(SystemInfoTest), t);
  }

  [Fact]
  public void TestGetTypeFromStringSearch()
  {
    Type? t = GetTypeFromString("log4net.Util.SystemInfo", false, false);
    // Test explicit case sensitive type load
    Assert.Same(typeof(SystemInfo), t);

    t = GetTypeFromString("LOG4NET.UTIL.SYSTEMINFO", false, true);
    // Test explicit case in-sensitive type load caps
    Assert.Same(typeof(SystemInfo), t);

    t = GetTypeFromString("log4net.util.systeminfo", false, true);
    // Test explicit case in-sensitive type load lower
    Assert.Same(typeof(SystemInfo), t);
  }

  [Fact]
  public void TestGetTypeFromStringFails1()
  {
    Type? t = GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST,LOG4NET.TESTS", false, false);
    // Test explicit case sensitive fails type load
    Assert.Null(t);

    Assert.Throws<TypeLoadException>(() => GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST,LOG4NET.TESTS", true, false));
  }

  [Fact]
  public void TestGetTypeFromStringFails2()
  {
    Type? t = GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST", false, false);
    // Test explicit case sensitive fails type load
    Assert.Null(t);

    Assert.Throws<TypeLoadException>(() => GetTypeFromString("LOG4NET.TESTS.UTIL.SYSTEMINFOTEST", true, false));
  }

  // Wraps SystemInfo.GetTypeFromString because the method relies on GetCallingAssembly, which is
  // unavailable in CoreFX. As a workaround, only overloads which explicitly take a Type or Assembly
  // are exposed for NETSTANDARD1_3.
  private static Type? GetTypeFromString(string typeName, bool throwOnError, bool ignoreCase)
    => SystemInfo.GetTypeFromString(typeName, throwOnError, ignoreCase);

  [Fact]
  public void EqualsIgnoringCase_BothNull_true()
    => Assert.True(SystemInfo.EqualsIgnoringCase(null, null));

  [Fact]
  public void EqualsIgnoringCase_LeftNull_false()
    => Assert.False(SystemInfo.EqualsIgnoringCase(null, "foo"));

  [Fact]
  public void EqualsIgnoringCase_RightNull_false()
    => Assert.False(SystemInfo.EqualsIgnoringCase("foo", null));

  [Fact]
  public void EqualsIgnoringCase_SameStringsSameCase_true()
    => Assert.True(SystemInfo.EqualsIgnoringCase("foo", "foo"));

  [Fact]
  public void EqualsIgnoringCase_SameStringsDifferentCase_true()
    => Assert.True(SystemInfo.EqualsIgnoringCase("foo", "FOO"));

  [Fact]
  public void EqualsIgnoringCase_DifferentStrings_false()
    => Assert.False(SystemInfo.EqualsIgnoringCase("foo", "foobar"));

  [PlatformFact(TestPlatforms.Windows | TestPlatforms.Linux | TestPlatforms.MacOS)]
  public void IsAndroid()
    => Assert.False(typeof(SystemInfo).GetPropertyValue<bool>("IsAndroid"));

  /// <summary>
  /// <see cref="SystemInfo.GetAppSetting"/> falls back to environment variables once the
  /// configuration system has failed - which is what happens under Native AOT, where
  /// System.Configuration is trimmed away.
  /// </summary>
  /// <remarks>
  /// <para>
  /// That failure cannot be provoked on a JIT runtime, so the latch that records it is flipped
  /// directly, the same way <see cref="IsAndroid"/> reaches a non-public member. The environment
  /// must stay untouched while the configuration system still works, otherwise a malformed
  /// <c>app.config</c> would silently change where every setting comes from.
  /// </para>
  /// </remarks>
  [Fact]
  public void GetAppSettingFallsBackToTheEnvironmentOnceConfigurationIsUnavailable()
  {
    const string Key = "log4net.Tests.AppSettingFallback";
    const string Value = "from-the-environment";

    bool original = AppSettingsUnavailable;
    using AutoTempEnvironmentVariable variable = new(Key, Value);
    try
    {
      AppSettingsUnavailable = false;
      Assert.Null(SystemInfo.GetAppSetting(Key));

      AppSettingsUnavailable = true;
      Assert.Equal(Value, SystemInfo.GetAppSetting(Key));
    }
    finally
    {
      AppSettingsUnavailable = original;
    }
  }

  /// <summary>
  /// A key that is missing from the environment as well reads as <see langword="null"/>, so the
  /// fallback leaves callers with the same "no such setting" answer they get from a working
  /// configuration system.
  /// </summary>
  [Fact]
  public void GetAppSettingReturnsNullForAnUnsetEnvironmentVariable()
  {
    bool original = AppSettingsUnavailable;
    try
    {
      AppSettingsUnavailable = true;
      Assert.Null(SystemInfo.GetAppSetting("log4net.Tests.NoSuchSettingAnywhere"));
    }
    finally
    {
      AppSettingsUnavailable = original;
    }
  }

  /// <summary>
  /// A configuration file that does not parse is reported, not routed to the environment - the
  /// behaviour on every runtime that has a working configuration system is unchanged.
  /// </summary>
  [Fact]
  public void MalformedConfigurationIsNotTreatedAsAMissingConfigurationSystem()
    => Assert.False(IsMissingConfigurationSystem(new ConfigurationErrorsException("malformed")));

  /// <summary>
  /// Native AOT surfaces a trimmed configuration system as a <see cref="ConfigurationErrorsException"/>,
  /// the same type a malformed file produces. The two are not told apart by guessing at the inner
  /// exception: on a runtime that has a configuration system at all, this is reported as an error.
  /// </summary>
  [Fact]
  public void TrimmedHostExceptionIsNotGuessedAtOnAJitRuntime()
    => Assert.False(IsMissingConfigurationSystem(
        new ConfigurationErrorsException("Configuration system failed to initialize",
          new MissingMethodException("No parameterless constructor defined for type 'System.Configuration.ClientConfigurationHost'."))));

  /// <summary>
  /// A deployment without the System.Configuration.ConfigurationManager assembly is recognised by
  /// the name of the assembly that could not be loaded.
  /// </summary>
  [Fact]
  public void MissingConfigurationAssemblyIsRecognised()
    => Assert.True(IsMissingConfigurationSystem(
      new FileNotFoundException("Could not load file or assembly", "System.Configuration.ConfigurationManager")));

  /// <summary>
  /// The application's own missing assembly is its problem, not evidence that the configuration
  /// system is gone, so it must keep being reported rather than silently redirecting every setting
  /// to the environment.
  /// </summary>
  [Fact]
  public void MissingApplicationAssemblyIsNotTreatedAsAMissingConfigurationSystem()
    => Assert.False(IsMissingConfigurationSystem(
      new ConfigurationErrorsException("An error occurred creating the configuration section handler",
        new FileNotFoundException("Could not load file or assembly", "Contoso.SectionHandlers"))));

  /// <summary>
  /// A process that hosts the runtime natively has no entry assembly for the configuration system
  /// to derive the config file path from, so it cannot read a config file whatever state that file
  /// is in. That is recognised and the environment stands in, rather than being reported as a
  /// malformed file on every setting log4net reads.
  /// </summary>
  [Fact]
  public void NativeHostExceptionIsRecognised()
    => Assert.True(IsMissingConfigurationSystem(
        new ConfigurationErrorsException("Configuration system failed to initialize",
          new PlatformNotSupportedException("Operation is not supported on this platform."))));

  /// <summary>
  /// Android is detected from the file system, not by starting <c>getprop</c> from <c>PATH</c>:
  /// that spawned a process at type initialisation on every Unix host, and let the first match on
  /// the path decide the answer.
  /// </summary>
  [PlatformFact(TestPlatforms.Linux | TestPlatforms.MacOS)]
  public void AndroidDetectionDoesNotRunGetpropFromThePath()
  {
    using AutoTempFolder folder = new();
    string marker = Path.Combine(folder.Path, "marker");
    string getprop = Path.Combine(folder.Path, "getprop");
    File.WriteAllText(getprop, $"#!/bin/sh\ntouch '{marker}'\necho ro.build.user\n");
#if NET
    if (!OperatingSystem.IsWindows())
    {
      File.SetUnixFileMode(getprop, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }
#endif
    using AutoTempEnvironmentVariable path = new("PATH",
      folder.Path + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));

    Assert.False(IsAndroidCore());
    Assert.False(File.Exists(marker), "getprop was started from PATH");
  }

  private static bool IsAndroidCore()
    => typeof(SystemInfo).Invoke<bool>(nameof(IsAndroidCore));

  private static bool IsMissingConfigurationSystem(Exception exception)
    => typeof(SystemInfo).Invoke<bool>(nameof(IsMissingConfigurationSystem), [exception]);

  /// <summary>
  /// The flag that makes <see cref="SystemInfo.GetAppSetting"/> read the environment instead of the
  /// configuration file.
  /// </summary>
  private static bool AppSettingsUnavailable
  {
    get => typeof(SystemInfo).GetFieldValue<bool>(FlagField);
    set => typeof(SystemInfo).SetFieldValue(FlagField, value);
  }

  private const string FlagField = "_configurationSystemUnavailable";

  /// <summary>The compiler names the parameter after the expression passed as the value.</summary>
  [Fact]
  public void TheParameterIsNamedAfterTheExpression()
  {
    int maxSize = -1;

    ArgumentOutOfRangeException exception = SystemInfo.CreateArgumentOutOfRangeException(maxSize, "message");

    Assert.Equal("maxSize", exception.ParamName);
    Assert.Equal(-1, exception.ActualValue);
    Assert.StartsWith("message", exception.Message, StringComparison.Ordinal);
  }

  /// <summary>A setter passes <c>value</c>, the name the runtime gives a setter's parameter.</summary>
  [Fact]
  public void ASetterNamesTheParameterValue()
    => Assert.Throws<ArgumentOutOfRangeException>("value", () => new log4net.Appender.TelnetAppender().SendQueueSize = 0);
}
