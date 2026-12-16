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

#if NET462_OR_GREATER

using System.IO;
using System.Runtime.Serialization.Formatters.Binary;

using log4net.Util;

using Xunit;

namespace log4net.Tests.Util;

/// <summary>
/// Used for internal unit testing the <see cref="PropertiesDictionary"/> class.
/// </summary>
/// <remarks>
/// Used for internal unit testing the <see cref="PropertiesDictionary"/> class.
/// </remarks>
public class PropertiesDictionaryTest
{
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2300:Do not use insecure deserializer BinaryFormatter")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2301:Do not use insecure deserializer BinaryFormatter")]
  public void TestSerialization()
  {
    PropertiesDictionary pd = new();

    for (int i = 0; i < 10; i++)
    {
      pd[i.ToString()] = i;
    }

    // Dictionary should have 10 items
    Assert.Equal(10, pd.Count);

    // Getter should act as IDictionary not IDictionary<TKey, TValue>
    Assert.Null(pd["notThere"]);

    // Serialize the properties into a memory stream
    BinaryFormatter formatter = new();
    MemoryStream memory = new();
    formatter.Serialize(memory, pd);

    // Deserialize the stream into a new properties dictionary
    memory.Position = 0;
    PropertiesDictionary pd2 = (PropertiesDictionary)formatter.Deserialize(memory);

    // Deserialized Dictionary should have 10 items
    Assert.Equal(10, pd2.Count);

    foreach (string key in pd.GetKeys())
    {
      Assert.True(Equals(pd[key], pd2[key]), $"Check Value Persisted for key [{key}]");
    }
  }
}

#endif
