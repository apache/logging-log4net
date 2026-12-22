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

using System.Collections;
using System.Collections.Generic;
using System.Linq;

using log4net.Util;

using NUnit.Framework;

namespace log4net.Tests.Util;

/// <summary>
/// Used for internal unit testing the <see cref="PropertiesDictionary"/> class.
/// </summary>
/// <remarks>
/// Used for internal unit testing the <see cref="PropertiesDictionary"/> class.
/// </remarks>
[TestFixture]
public class PropertiesDictionaryTest
{
  /// <summary>
  /// Both properties dictionaries hand out <see cref="DictionaryEntry"/> through <see cref="IDictionary"/>.
  /// </summary>
  [TestCaseSource(nameof(BothDictionaries))]
  public void IDictionaryEnumeratesDictionaryEntries(IDictionary dictionary)
  {
    IDictionaryEnumerator enumerator = dictionary.EnsureNotNull().GetEnumerator();
    Assert.That(enumerator.MoveNext(), Is.True);
    Assert.That(enumerator.Current, Is.EqualTo(new DictionaryEntry("payee", "carol")));

    List<object> keys = [];
    foreach (DictionaryEntry entry in dictionary)
    {
      keys.Add(entry.Key);
    }
    Assert.That(keys, Is.EqualTo(new[] { "payee" }));
  }

  /// <summary>
  /// Both properties dictionaries hand out <see cref="DictionaryEntry"/> through <see cref="IEnumerable"/>, as before 3.0.0.
  /// </summary>
  [TestCaseSource(nameof(BothDictionaries))]
  public void IEnumerableEnumeratesDictionaryEntries(IDictionary dictionary)
    => Assert.That(dictionary.Cast<DictionaryEntry>(), Is.EqualTo(new[] { new DictionaryEntry("payee", "carol") }));

  /// <summary>
  /// Pin, passes without the fix too: <see cref="IDictionaryEnumerator.Key"/>, <see cref="IDictionaryEnumerator.Value"/>,
  /// <see cref="IDictionaryEnumerator.Entry"/> and <see cref="IEnumerator.Reset"/>.
  /// </summary>
  [TestCaseSource(nameof(BothDictionaries))]
  public void IDictionaryEnumeratorGivesKeyValueAndEntryAfterReset(IDictionary dictionary)
  {
    IDictionaryEnumerator enumerator = dictionary.EnsureNotNull().GetEnumerator();
    Assert.That(enumerator.MoveNext(), Is.True);
    Assert.That(enumerator.MoveNext(), Is.False);
    enumerator.Reset();
    Assert.That(enumerator.MoveNext(), Is.True);

    Assert.That(enumerator.Key, Is.EqualTo("payee"));
    Assert.That(enumerator.Value, Is.EqualTo("carol"));
    Assert.That(enumerator.Entry, Is.EqualTo(new DictionaryEntry("payee", "carol")));
  }

  /// <summary>
  /// Pin, passes without the fix too: the generic enumerator still hands out <see cref="KeyValuePair{TKey, TValue}"/>.
  /// </summary>
  [Test]
  public void GenericEnumeratorGivesKeyValuePairs()
  {
    List<KeyValuePair<string, object?>> pairs = [];
    foreach (KeyValuePair<string, object?> pair in new ReadOnlyPropertiesDictionary(Payee()))
    {
      pairs.Add(pair);
    }
    Assert.That(pairs, Is.EqualTo(new[] { new KeyValuePair<string, object?>("payee", "carol") }));
  }

  private static PropertiesDictionary Payee() => new() { ["payee"] = "carol" };

  private static IEnumerable<TestCaseData> BothDictionaries()
  {
    yield return new TestCaseData(Payee()).SetName("{m}(PropertiesDictionary)");
    yield return new TestCaseData(new ReadOnlyPropertiesDictionary(Payee())).SetName("{m}(ReadOnlyPropertiesDictionary)");
  }
}
