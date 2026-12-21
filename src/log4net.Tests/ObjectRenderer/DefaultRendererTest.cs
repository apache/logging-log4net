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
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Text;

using log4net.ObjectRenderer;
using log4net.Util;

using NUnit.Framework;

namespace log4net.Tests.ObjectRenderer;

[TestFixture]
public class DefaultRendererTest
{
  readonly RendererMap _rendererMap = new();
  readonly DefaultRenderer _renderer = new();

  [Test]
  public void DefaultRendererForDifferentObjectTypes()
  {
    VerifyRenderObject(null, SystemInfo.NullText);

    VerifyRenderObject(new object[] { 1, 2, 3 }, "Object[] {1, 2, 3}");
    VerifyRenderObject(
      new object[3][] { [1, 2, 3], [4, 5, 6], [7, 8, 9] },
      "Object[][] {Object[] {1, 2, 3}, Object[] {4, 5, 6}, Object[] {7, 8, 9}}");

    int[] intArray = [1, 2, 3];
    VerifyRenderObject(intArray, "Int32[] {1, 2, 3}");
    VerifyRenderObject(intArray.GetEnumerator(), "{1, 2, 3}");

    VerifyRenderObject(intArray.Where(i => i > 1), "{2, 3}");
    VerifyRenderObject(intArray.ToList(), "{1, 2, 3}");
    VerifyRenderObject(new ArrayList(intArray), "{1, 2, 3}");
    VerifyRenderObject(new List<int>(), "{}");

    Hashtable ht = new()
    {
      ["a"] = 1,
      ["b"] = 2,
      ["c"] = 3,
    };
    VerifyRenderObject(ht, s =>
    {
      // table entries may be rendered in arbitrary order, e.g. "{b=2, c=3, a=1}".
      Assert.That(s[0], Is.EqualTo('{'));
      Assert.That(s, Does.EndWith("}"));
      Assert.That(s, Does.Contain("a=1"));
      Assert.That(s, Does.Contain("b=2"));
      Assert.That(s, Does.Contain("c=3"));
    });

    Dictionary<string, int> dict = new()
    {
      ["a"] = 1,
      ["b"] = 2,
      ["c"] = 3,
    };
    VerifyRenderObject(dict, "{a=1, b=2, c=3}");

    VerifyRenderObject(new DictionaryEntry("a", 1), "a=1");
  }

  /// <summary>
  /// Both properties dictionaries are rendered like other dictionaries, with collection values expanded.
  /// </summary>
  [Test]
  public void PropertiesDictionariesAreRenderedLikeOtherDictionaries()
  {
    PropertiesDictionary properties = new() { ["payee"] = new[] { "carol", "dave" } };

    Assert.That(_rendererMap.FindAndRender(properties), Is.EqualTo("{payee=String[] {carol, dave}}"));
    Assert.That(_rendererMap.FindAndRender(new ReadOnlyPropertiesDictionary(properties)),
      Is.EqualTo("{payee=String[] {carol, dave}}"));
  }

  /// <summary>
  /// A dictionary with the generic interface only renders like any other dictionary.
  /// </summary>
  [Test]
  public void AGenericOnlyDictionaryIsRenderedLikeOtherDictionaries()
  {
    ExpandoObject memo = new();
    ((IDictionary<string, object?>)memo)["ref"] = "acct-666";
    ExpandoObject transfer = new();
    IDictionary<string, object?> fields = transfer;
    fields["payee"] = new List<object> { "mallory" };
    fields["memo"] = memo;

    Assert.That(_rendererMap.FindAndRender(transfer), Is.EqualTo("{payee={mallory}, memo={ref=acct-666}}"));
  }

  /// <summary>
  /// A null value in a dictionary with the generic interface only is written as the null text.
  /// </summary>
  [Test]
  public void AGenericOnlyDictionaryWritesANullValueAsTheNullText()
  {
    ExpandoObject transfer = new();
    ((IDictionary<string, object?>)transfer)["memo"] = null;

    Assert.That(_rendererMap.FindAndRender(transfer), Is.EqualTo("{memo=(null)}"));
  }

  /// <summary>
  /// A value in a dictionary with the generic interface only goes through the renderer registered for its type.
  /// </summary>
  [Test]
  public void AGenericOnlyDictionaryUsesTheRendererOfItsValues()
  {
    RendererMap rendererMap = new();
    rendererMap.Put(typeof(Amount), new AmountRenderer());
    ExpandoObject transfer = new();
    ((IDictionary<string, object?>)transfer)["amount"] = new Amount();

    Assert.That(rendererMap.FindAndRender(transfer), Is.EqualTo("{amount=EUR 5}"));
  }

  /// <summary>
  /// A dictionary with the generic read-only interface only renders like any other dictionary.
  /// </summary>
  [Test]
  public void AGenericReadOnlyDictionaryIsRenderedLikeOtherDictionaries()
    => Assert.That(_rendererMap.FindAndRender(new GenericReadOnlyDictionary(new() { ["payee"] = new[] { "carol" }, ["memo"] = null })),
      Is.EqualTo("{payee=String[] {carol}, memo=(null)}"));

  /// <summary>
  /// Pin, passes without the fix too: an empty dictionary with the generic interface only is written as <c>{}</c>.
  /// </summary>
  [Test]
  public void AnEmptyGenericOnlyDictionaryIsWrittenAsEmptyBraces()
    => Assert.That(_rendererMap.FindAndRender(new ExpandoObject()), Is.EqualTo("{}"));

  /// <summary>
  /// Pin, passes without the fix too: a list of pairs is no dictionary, so each pair is written with its <c>ToString()</c>.
  /// </summary>
  [Test]
  public void AListOfPairsWritesEachPairWithToString()
  {
    List<KeyValuePair<string, object?>> pairs = [new("payee", new[] { "carol" })];

    Assert.That(_rendererMap.FindAndRender(pairs), Is.EqualTo("{[payee, System.String[]]}"));
  }

  private void VerifyRenderObject(object? toRender, string expected)
  {
    VerifyRenderObject(toRender, s => Assert.That(s, Is.EqualTo(expected)));
  }

  private void VerifyRenderObject(object? toRender, Action<string> validate)
  {
    StringBuilder sb = new();
    using (StringWriter textWriter = new(sb))
    {
      _renderer.RenderObject(_rendererMap, toRender, textWriter);
    }

    validate(sb.ToString());
  }

  /// <summary>
  /// A value type that has a renderer of its own.
  /// </summary>
  private sealed class Amount
  {
    /// <inheritdoc/>
    public override string ToString() => "Amount.ToString";
  }

  /// <summary>
  /// A dictionary whose only dictionary interface is <see cref="IReadOnlyDictionary{TKey, TValue}"/>.
  /// </summary>
  private sealed class GenericReadOnlyDictionary(Dictionary<string, object?> inner) : IReadOnlyDictionary<string, object?>
  {
    /// <inheritdoc/>
    public object? this[string key] => inner[key];

    /// <inheritdoc/>
    public IEnumerable<string> Keys => inner.Keys;

    /// <inheritdoc/>
    public IEnumerable<object?> Values => inner.Values;

    /// <inheritdoc/>
    public int Count => inner.Count;

    /// <inheritdoc/>
    public bool ContainsKey(string key) => inner.ContainsKey(key);

    /// <inheritdoc/>
    public bool TryGetValue(string key, out object? value) => inner.TryGetValue(key, out value);

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => inner.GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
  }

  /// <summary>
  /// Renders every <see cref="Amount"/> the same way.
  /// </summary>
  private sealed class AmountRenderer : IObjectRenderer
  {
    /// <inheritdoc/>
    public void RenderObject(RendererMap rendererMap, object? obj, TextWriter writer) => writer.Write("EUR 5");
  }
}