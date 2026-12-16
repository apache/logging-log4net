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

using log4net.Core;

using Xunit;

namespace log4net.Tests.Core;

/// <summary>
/// Used for internal unit testing the <see cref="LevelMap"/> class.
/// </summary>
public sealed class LevelMapTest
{
  /// <summary>
  /// Tests the creation of a <see cref="LevelMap"/> and calling its <see cref="LevelMap.Clear"/> method
  /// </summary>
  [Fact]
  public void LevelMapCreateClear()
  {
    LevelMap map = new();
    LevelCollection allLevels = map.AllLevels;
    Assert.Empty(allLevels);
    Assert.Null(map["nonexistent"]);

    map.Add("level1234", 1234, "displayName");
    allLevels = map.AllLevels;
    Assert.Single(allLevels);
    Assert.Equal("level1234", allLevels[0].Name);
    Assert.Equal("displayName", allLevels[0].DisplayName);
    Assert.Equal(1234, allLevels[0].Value);
    Level? level1234 = map["level1234"];
    Assert.NotNull(level1234);
    Assert.Same(level1234, allLevels[0]);

    Level lookupLevel = map.LookupWithDefault(level1234!);
    Assert.Same(level1234, lookupLevel);

    Level otherLevel = new(5678, "level5678", "display");
    lookupLevel = map.LookupWithDefault(otherLevel);
    Assert.Same(otherLevel, lookupLevel);
    Assert.Same(otherLevel, map["LEVEL5678"]);

    map.Clear();
    allLevels = map.AllLevels;
    Assert.Empty(allLevels);
    Assert.Null(map["level1234"]);
    Assert.Null(map["LEVEL5678"]);
  }

  /// <summary>
  /// The name is a string, so a call that still passes it twice would compile with the arguments shifted.
  /// </summary>
  [Fact]
  public void AnEmptyLevelNameNamesItsParameter()
    => Assert.Throws<ArgumentOutOfRangeException>("name", () => new LevelMap().Add(string.Empty, 1, null));
}
