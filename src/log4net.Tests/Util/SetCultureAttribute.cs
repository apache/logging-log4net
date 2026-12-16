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
using System.Globalization;
using System.Reflection;

using Xunit.v3;

namespace log4net.Tests;

/// <summary>Runs a test in the given culture and restores the previous one afterwards.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SetCultureAttribute(string name) : BeforeAfterTestAttribute
{
  private CultureInfo? _previous;

  /// <summary>The name of the culture.</summary>
  public string Name => name;

  /// <inheritdoc/>
  public override void Before(MethodInfo methodUnderTest, IXunitTest test)
  {
    _previous = CultureInfo.CurrentCulture;
    CultureInfo.CurrentCulture = new CultureInfo(name, false);
  }

  /// <inheritdoc/>
  public override void After(MethodInfo methodUnderTest, IXunitTest test) => CultureInfo.CurrentCulture = _previous!;
}
