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
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Xunit;

namespace log4net.Tests;

/// <summary>The operating systems a test can be limited to.</summary>
[Flags]
public enum TestPlatforms
{
  /// <summary>No platform.</summary>
  None = 0,

  /// <summary>Microsoft Windows.</summary>
  Windows = 1,

  /// <summary>Linux.</summary>
  Linux = 2,

  /// <summary>Apple macOS.</summary>
  MacOS = 4,

  /// <summary>Everything but Windows.</summary>
  Unix = Linux | MacOS
}

/// <summary>A <see cref="FactAttribute"/> that is skipped outside the given platforms.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PlatformFactAttribute : FactAttribute
{
  /// <summary>Limits the test to <paramref name="platforms"/>.</summary>
  public PlatformFactAttribute(
    TestPlatforms platforms,
    [CallerFilePath] string? sourceFilePath = null,
    [CallerLineNumber] int sourceLineNumber = -1)
    : base(sourceFilePath, sourceLineNumber)
  {
    Platforms = platforms;
    Skip = GetSkipReason(platforms)!;
  }

  /// <summary>The platforms the test runs on.</summary>
  public TestPlatforms Platforms { get; }

  /// <summary>Why a test limited to <paramref name="platforms"/> cannot run here, or <see langword="null"/>.</summary>
  internal static string? GetSkipReason(TestPlatforms platforms)
  {
    TestPlatforms current = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? TestPlatforms.Windows
      : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? TestPlatforms.Linux
      : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? TestPlatforms.MacOS
      : TestPlatforms.None;
    return (platforms & current) == TestPlatforms.None ? $"Runs only on {platforms}." : null;
  }
}

/// <summary>A <see cref="TheoryAttribute"/> that is skipped outside the given platforms.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PlatformTheoryAttribute : TheoryAttribute
{
  /// <summary>Limits the test to <paramref name="platforms"/>.</summary>
  public PlatformTheoryAttribute(
    TestPlatforms platforms,
    [CallerFilePath] string? sourceFilePath = null,
    [CallerLineNumber] int sourceLineNumber = -1)
    : base(sourceFilePath, sourceLineNumber)
  {
    Platforms = platforms;
    Skip = PlatformFactAttribute.GetSkipReason(platforms)!;
  }

  /// <summary>The platforms the test runs on.</summary>
  public TestPlatforms Platforms { get; }
}
