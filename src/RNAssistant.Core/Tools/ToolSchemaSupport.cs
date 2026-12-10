using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RNAssistant.Core.Tools
{
    public static class ToolSchemaSupport
    {
        private static readonly HashSet<string> SupportedSchemaKeywords = new HashSet<string>(
            new[]
            {
                "type", "description", "properties", "required", "additionalProperties", "items", "anyOf",
                "enum", "const", "default", "minimum", "maximum", "minLength", "maxLength", "minItems", "maxItems", "pattern"
            },
            StringComparer.Ordinal);

        // A prompt hint only. The parser and dispatcher always use the full contract.
        internal static string CompactArguments(ToolCatalogEntry tool)
        {
            const int maxShapeLength = 288;
            if (!TryParse(tool, out var schema, out _)) return null;
            var alternatives = schema["anyOf"] as JArray;
            if (alternatives != null && !HasRequiredOnlyAlternatives(schema))
            {
                // Each branch owns its fields. A union of property names would
                // suggest combinations that no single branch accepts.
                var branches = new List<string>();
                foreach (var branch in alternatives.OfType<JObject>())
                {
                    if ((string)(branch["type"] as JValue) != "object" || branch["anyOf"] != null) return null;
                    var variant = ObjectShape(branch);
                    if (variant == null || branches.Contains(variant)) return null;
                    branches.Add(variant);
                }
                var choices = string.Join(" or ", branches);
                return choices.Length <= maxShapeLength ? choices : null;
            }
            var shape = ObjectShape(schema);
            if (shape == null) return null;
            if (alternatives != null) shape += RequiredChoices(alternatives);
            if (shape.Length > maxShapeLength) return null;
            // A lone selector such as "target" often names a specific discovery
            // result. Keep its meaning when omitting the full descriptor.
            var fields = (JObject)schema["properties"];
            var description = fields.Count == 1 ? (string)fields.Properties().Single().Value["description"] : null;
            return !string.IsNullOrWhiteSpace(description) && description.Length <= 160
                ? shape + " — " + description.Replace('\r', ' ').Replace('\n', ' ') : shape;
        }

        private static string ArgumentShape(JObject schema)
        {
            if (schema == null || schema["anyOf"] != null) return null;
            if (schema["const"] is JToken literal)
                return literal is JValue ? literal.ToString(Formatting.None) : null;
            if (schema["enum"] is JArray allowed)
            {
                if (allowed.Count == 0 || allowed.Any(value => !(value is JValue))) return null;
                if (allowed.Count == 1) return allowed[0].ToString(Formatting.None);
                return "(" + string.Join("|", allowed.Select(value => value.ToString(Formatting.None))) + ")";
            }
            if (schema["type"] is JArray types)
            {
                if (ContainsType(types, "array") || ContainsType(types, "object") ||
                    schema["minimum"] != null || schema["maximum"] != null) return null;
                return "(" + string.Join("|", types.Values<string>()) + ")";
            }
            var type = (string)(schema["type"] as JValue);
            switch (type)
            {
                case "string": case "boolean": return type;
                case "integer": case "number":
                    var min = schema["minimum"]?.ToString(Formatting.None);
                    var max = schema["maximum"]?.ToString(Formatting.None);
                    return min == null && max == null ? type : type + "[" + min + ".." + max + "]";
                case "array":
                    var item = ArgumentShape(schema["items"] as JObject);
                    return item == null ? null : item + "[]";
                case "object": return ObjectShape(schema);
                default: return null;
            }
        }

        private static string ObjectShape(JObject schema)
        {
            if (schema["const"] != null || schema["enum"] != null ||
                (bool?)schema["additionalProperties"] != false || !(schema["properties"] is JObject properties))
                return null;
            var required = new HashSet<string>((schema["required"] as JArray ?? new JArray()).Values<string>(), StringComparer.Ordinal);
            var fields = new List<string>();
            foreach (var property in properties.Properties())
            {
                if (!Regex.IsMatch(property.Name, @"\A[A-Za-z_][A-Za-z0-9_]*\z")) return null;
                var shape = ArgumentShape(property.Value as JObject);
                if (shape == null) return null;
                fields.Add(property.Name + (required.Contains(property.Name) ? "" : "?") +
                    (shape == "string" ? "" : ":" + shape));
            }
            return "{" + string.Join(",", fields) + "}";
        }

        private static string RequiredChoices(JArray alternatives)
        {
            var groups = new List<string>();
            foreach (var branch in alternatives)
            {
                var names = branch["required"].Values<string>().ToArray();
                if (names.Length == 0) return "";
                groups.Add(names.Length == 1 ? names[0] : "(" + string.Join(" and ", names) + ")");
            }
            return " requires " + string.Join(" or ", groups);
        }

        public static bool TryParse(ToolCatalogEntry tool, out JObject schema, out string error)
        {
            schema = null;
            error = null;
            if (tool == null)
            {
                error = "Tool definition is null.";
                return false;
            }

            JObject parsed;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(
                    string.IsNullOrWhiteSpace(tool.ArgumentSchemaJson) ? "{}" : tool.ArgumentSchemaJson))
                {
                    DateParseHandling = DateParseHandling.None
                })
                {
                    parsed = JObject.Load(reader,
                        new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) throw new JsonReaderException("More than one JSON value in argumentSchemaJson.");
                }
            }
            catch (JsonException ex)
            {
                error = "Invalid argumentSchemaJson: " + ex.Message;
                return false;
            }

            if (!parsed.Properties().Any())
            {
                error = "argumentSchemaJson must be a formal JSON Schema object with type=object and properties.";
                return false;
            }

            if (parsed["type"] == null ||
                parsed["type"].Type != JTokenType.String ||
                !string.Equals((string)parsed["type"], "object",
                    StringComparison.OrdinalIgnoreCase) ||
                !(parsed["properties"] is JObject))
            {
                error = "argumentSchemaJson must be a formal JSON Schema object with type=object and properties.";
                return false;
            }

            var required = parsed["required"] as JArray;
            if (required == null || required.Any(item => item.Type != JTokenType.String))
            {
                error = "argumentSchemaJson.required must be an array of property names.";
                return false;
            }

            var additionalProperties = parsed["additionalProperties"];
            if (additionalProperties == null || additionalProperties.Type != JTokenType.Boolean || additionalProperties.Value<bool>())
            {
                error = "argumentSchemaJson.additionalProperties must be false.";
                return false;
            }

            var properties = (JObject)parsed["properties"];
            var ambiguousProperty = properties.Properties()
                .GroupBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (ambiguousProperty != null)
            {
                error = "argumentSchemaJson.properties contains names that differ only by case: " + ambiguousProperty.Key + ".";
                return false;
            }
            var requiredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in required.Values<string>())
            {
                if (!requiredNames.Add(name))
                {
                    error = "argumentSchemaJson.required contains duplicate property " + name + ".";
                    return false;
                }
                if (properties[name] == null)
                {
                    error = "argumentSchemaJson.required references unknown property " + name + ".";
                    return false;
                }
            }

            foreach (var property in properties.Properties())
            {
                var propertySchema = property.Value as JObject;
                if (propertySchema == null)
                {
                    error = "argumentSchemaJson.properties." + property.Name + " must be an object.";
                    return false;
                }
                if (propertySchema["description"] == null ||
                    propertySchema["description"].Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace((string)propertySchema["description"]))
                {
                    error = "argumentSchemaJson.properties." + property.Name + ".description is required.";
                    return false;
                }
                if (!HasValidType(propertySchema["type"]))
                {
                    error = "argumentSchemaJson.properties." + property.Name + ".type is invalid.";
                    return false;
                }
                if (ContainsType(propertySchema["type"], "array") && !(propertySchema["items"] is JObject))
                {
                    error = "argumentSchemaJson.properties." + property.Name + ".items is required for arrays.";
                    return false;
                }
                if (propertySchema["default"] != null && !MatchesType(propertySchema["default"], propertySchema["type"]))
                {
                    error = "argumentSchemaJson.properties." + property.Name + ".default has the wrong JSON type.";
                    return false;
                }
            }

            if (!ValidateSchemaNode(parsed, "argumentSchemaJson", out error))
            {
                return false;
            }

            schema = (JObject)parsed.DeepClone();
            schema["type"] = "object";
            return true;
        }

        public static JObject ForStructuredOutput(JObject schema, bool keepDescriptions = false)
        {
            var clone = schema == null ? EmptyObjectSchema() : (JObject)schema.DeepClone();
            VisitSchemaNodes(clone, node =>
            {
                if (HasRequiredOnlyAlternatives(node))
                    node["anyOf"] = new JArray(EffectiveAlternatives(node).ToArray());
            });
            CollapseObjectAnyOfConstraints(clone);
            MakeOptionalPropertiesNullable(clone);
            MakeObjectSchemasStrict(clone);
            RemoveStructuredOutputAnnotations(clone, keepDescriptions);
            return clone;
        }

        public static bool TryValidateDomainIdentityRationales(
            JObject schema, out string propertyName)
        {
            return TryValidateDomainIdentityRationales(
                schema, string.Empty, out propertyName);
        }

        private static bool TryValidateDomainIdentityRationales(
            JObject schema, string parentPath, out string propertyName)
        {
            propertyName = null;
            var properties = schema == null
                ? null : schema["properties"] as JObject;
            foreach (var property in properties == null
                ? Enumerable.Empty<JProperty>() : properties.Properties())
            {
                var path = string.IsNullOrEmpty(parentPath)
                    ? property.Name : parentPath + "." + property.Name;
                if (IsPlumbingShapedArgument(property.Name))
                {
                    var description = (string)property.Value["description"] ??
                        string.Empty;
                    const string marker = "Domain identity rationale:";
                    var markerIndex = description.IndexOf(
                        marker, StringComparison.OrdinalIgnoreCase);
                    var explanation = markerIndex < 0
                        ? string.Empty
                        : description.Substring(
                            markerIndex + marker.Length).Trim();
                    if (explanation.Length < 8)
                    {
                        propertyName = path;
                        return false;
                    }
                }
                var child = property.Value as JObject;
                if (child != null &&
                    !TryValidateDomainIdentityRationales(
                        child, path, out propertyName)) return false;
                var items = child == null ? null : child["items"] as JObject;
                if (items != null &&
                    !TryValidateDomainIdentityRationales(
                        items, path + "[]", out propertyName)) return false;
            }
            var alternatives = schema == null
                ? null : schema["anyOf"] as JArray;
            foreach (var alternative in alternatives == null
                ? Enumerable.Empty<JObject>() : alternatives.OfType<JObject>())
            {
                if (!TryValidateDomainIdentityRationales(
                        alternative, parentPath, out propertyName)) return false;
            }
            return true;
        }

        public static JObject ForPrompt(JObject schema)
        {
            var clone = schema == null ? EmptyObjectSchema() : (JObject)schema.DeepClone();
            CollapseObjectAnyOfConstraints(clone);
            return clone;
        }

        public static void RemoveOptionalNulls(JToken value, JObject schema)
        {
            if (value == null || schema == null) return;

            var alternatives = schema["anyOf"] as JArray;
            if (alternatives != null)
            {
                JObject discriminatorMatch = null;
                foreach (var candidate in EffectiveAlternatives(schema))
                {
                    if (discriminatorMatch == null && MatchesDiscriminator(value, candidate)) discriminatorMatch = candidate;
                    var clone = value.DeepClone();
                    RemoveOptionalNulls(clone, candidate);
                    string ignored;
                    if (!ValidateValue(clone, candidate, "$", false, out ignored)) continue;
                    CopyValidatedValue(value, clone);
                    return;
                }
                if (discriminatorMatch != null)
                {
                    RemoveOptionalNulls(value, discriminatorMatch);
                    return;
                }
            }

            var array = value as JArray;
            if (array != null)
            {
                var itemSchema = schema["items"] as JObject;
                if (itemSchema == null) return;
                foreach (var item in array) RemoveOptionalNulls(item, itemSchema);
                return;
            }

            var obj = value as JObject;
            if (obj == null) return;
            var properties = schema["properties"] as JObject ?? new JObject();
            var required = new HashSet<string>(
                (schema["required"] as JArray ?? new JArray()).Values<string>(),
                StringComparer.Ordinal);
            foreach (var property in obj.Properties().ToList())
            {
                var childSchema = properties[property.Name] as JObject;
                if (childSchema == null) continue;
                if ((property.Value.Type == JTokenType.Null || property.Value.Type == JTokenType.Undefined) &&
                    !required.Contains(property.Name) &&
                    !ContainsType(childSchema["type"], "null"))
                {
                    property.Remove();
                    continue;
                }
                RemoveOptionalNulls(property.Value, childSchema);
            }
        }

        // Model and direct runtime input only. Do not coerce scalars, source text,
        // nullable/union values or branch-dependent schemas. Each caller validates
        // the complete normalized tree against the original captured schema.
        internal static void NormalizeSingletonArrays(JToken value, JObject schema)
        {
            if (value == null || schema == null || schema["anyOf"] != null) return;
            var array = value as JArray;
            if (array != null)
            {
                foreach (var item in array) NormalizeSingletonArrays(item, schema["items"] as JObject);
                return;
            }
            var obj = value as JObject;
            var properties = schema["properties"] as JObject;
            if (obj == null || properties == null) return;
            foreach (var property in obj.Properties())
            {
                var child = properties[property.Name] as JObject;
                if (child == null || child["anyOf"] != null) continue;
                if (child["type"]?.Type == JTokenType.String && (string)child["type"] == "array" &&
                    !(property.Value is JArray) && property.Value.Type != JTokenType.Null &&
                    child["items"] is JObject)
                {
                    var candidate = new JArray(property.Value.DeepClone());
                    NormalizeSingletonArrays(candidate, child);
                    string error;
                    if (ValidateValue(candidate, child, "$", false, out error)) property.Value = candidate;
                }
                NormalizeSingletonArrays(property.Value, child);
            }
        }

        // Some providers repeat arguments or the whole call inside arguments.
        // Strip one layer only when every discarded field is transport metadata.
        internal static JObject UnwrapModelArguments(string toolId, JObject arguments, JObject schema)
        {
            if (!(arguments["arguments"] is JObject inner)) return arguments;
            if (arguments.Count != 1 && (arguments.Count != 2 || arguments["name"]?.Type != JTokenType.String ||
                !string.Equals((string)arguments["name"], toolId, StringComparison.Ordinal))) return arguments;

            bool DeclaresWrapperField(JObject fields) => fields != null && arguments.Properties()
                .Any(field => fields.Property(field.Name, StringComparison.OrdinalIgnoreCase) != null);
            if (DeclaresWrapperField(schema["properties"] as JObject) ||
                inner.Properties().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
                return arguments;

            var branches = schema["anyOf"] == null ? new[] { schema } : EffectiveAlternatives(schema);
            JObject effective = null;
            foreach (var branch in branches)
            {
                if (branch["anyOf"] != null || (bool?)branch["additionalProperties"] != false ||
                    !(branch["properties"] is JObject fields) || DeclaresWrapperField(fields))
                    return arguments;
                // Overlapping alternatives can accept the same payload. Check
                // agreement on defaults on copies, keeping the proposal literal.
                var candidate = (JObject)inner.DeepClone();
                if (!ValidateArguments(candidate, branch, false, out _)) continue;
                if (!ValidateArguments(candidate, branch, true, out _) ||
                    (effective != null && !JToken.DeepEquals(effective, candidate))) return arguments;
                effective = candidate;
            }
            return effective != null ? inner : arguments;
        }

        public static bool ValidateArguments(JObject arguments, JObject schema, bool applyDefaults, out string error)
        {
            arguments = arguments ?? new JObject();
            schema = schema ?? EmptyObjectSchema();
            try
            {
                return ValidateValue(arguments, schema, "$", applyDefaults, out error);
            }
            catch (Exception ex) when (ex is FormatException || ex is OverflowException ||
                ex is InvalidCastException || ex is RegexMatchTimeoutException)
            {
                error = "Tool schema contains an invalid constraint: " + ex.Message;
                return false;
            }
        }

        private static JObject EmptyObjectSchema()
        {
            return new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject(),
                ["required"] = new JArray(),
                ["additionalProperties"] = false
            };
        }

        // Visit schema nodes, never the property-name map or literal values in
        // const/enum/default. A domain argument may itself be named description,
        // default or type. These are the child-schema positions supported above.
        internal static void VisitSchemaNodes(JObject schema, Action<JObject> visit)
        {
            if (schema == null) return;
            var properties = schema["properties"] as JObject;
            if (properties != null)
                foreach (var property in properties.Properties().ToArray())
                    VisitSchemaNodes(property.Value as JObject, visit);
            VisitSchemaNodes(schema["items"] as JObject, visit);
            var alternatives = schema["anyOf"] as JArray;
            if (alternatives != null)
                foreach (var alternative in alternatives.OfType<JObject>().ToArray())
                    VisitSchemaNodes(alternative, visit);
            visit(schema);
        }

        private static void RemoveStructuredOutputAnnotations(JObject schema, bool keepDescriptions)
        {
            VisitSchemaNodes(schema, node =>
            {
                if (!keepDescriptions) node.Property("description")?.Remove();
                node.Property("default")?.Remove();
            });
        }

        private static bool ValidateValue(JToken value, JObject schema, string path, bool applyDefaults, out string error)
        {
            error = null;
            var anyOf = schema["anyOf"] as JArray;
            if (anyOf == null) return ValidateSingleValue(value, schema, path, applyDefaults, out error);
            if (value is JObject supplied && HasRequiredOnlyAlternatives(schema))
            {
                // All groups share the same fields and defaults. Validate them
                // once and publish defaults only after a whole group matches.
                var candidate = (JObject)supplied.DeepClone();
                if (!ValidateSingleValue(candidate, schema, path, applyDefaults, out error)) return false;
                if (!anyOf.Any(group => group["required"].Values<string>().All(name => candidate[name] != null)))
                {
                    error = path + RequiredChoices(anyOf) + ".";
                    return false;
                }
                CopyValidatedValue(supplied, candidate);
                return true;
            }

            string firstError = null;
            string discriminatorError = null;
            string closestError = null;
            var closestScore = int.MinValue;
            foreach (var candidate in EffectiveAlternatives(schema))
            {
                string candidateError;
                var clone = value == null ? null : value.DeepClone();
                if (ValidateValue(clone, candidate, path, applyDefaults, out candidateError))
                {
                    CopyValidatedValue(value, clone);
                    return true;
                }
                if (firstError == null) firstError = candidateError;
                if (MatchesDiscriminator(value, candidate)) discriminatorError = candidateError;
                var score = AlternativeMatchScore(value, candidate);
                if (score > closestScore)
                {
                    closestScore = score;
                    closestError = candidateError;
                }
            }
            error = discriminatorError ?? closestError ?? firstError ?? path + " does not match any allowed schema.";
            return false;
        }

        private static bool ValidateSingleValue(JToken value, JObject schema, string path, bool applyDefaults, out string error)
        {
            error = null;
            if (!MatchesType(value, schema["type"]))
            {
                error = path + " has the wrong JSON type. Expected " + schema["type"]?.ToString(Formatting.None) + ".";
                return false;
            }

            var enumValues = schema["enum"] as JArray;
            if (enumValues != null && !enumValues.Any(item => JToken.DeepEquals(item, value)))
            {
                error = path + " is not one of the allowed values.";
                if (enumValues.Count <= 32)
                {
                    var choices = enumValues.ToString(Formatting.None);
                    if (choices.Length <= 256) error += " Allowed values: " + choices + ".";
                }
                return false;
            }
            var constant = schema["const"];
            if (constant != null && !JToken.DeepEquals(constant, value))
            {
                error = path + " does not match the required constant value.";
                return false;
            }

            if (value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
            {
                var number = value.Value<double>();
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    error = path + " must be a finite JSON number.";
                    return false;
                }
                if (schema["minimum"] != null && number < schema["minimum"].Value<double>())
                {
                    error = path + " is below the minimum value " + schema["minimum"].ToString(Formatting.None) + ".";
                    return false;
                }
                if (schema["maximum"] != null && number > schema["maximum"].Value<double>())
                {
                    error = path + " is above the maximum value " + schema["maximum"].ToString(Formatting.None) + ".";
                    return false;
                }
            }

            var text = value == null ? null : value.Type == JTokenType.String ? value.Value<string>() : null;
            if (text != null)
            {
                if (schema["minLength"] != null && text.Length < schema["minLength"].Value<int>())
                {
                    error = path + " is shorter than minLength=" + schema["minLength"].ToString(Formatting.None) + ".";
                    return false;
                }
                if (schema["maxLength"] != null && text.Length > schema["maxLength"].Value<int>())
                {
                    error = path + " is longer than maxLength=" + schema["maxLength"].ToString(Formatting.None) + ".";
                    return false;
                }
                var pattern = (string)schema["pattern"];
                if (pattern != null && !Regex.IsMatch(text, pattern,
                    RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
                {
                    error = path + " does not match the required pattern.";
                    return false;
                }
            }

            var array = value as JArray;
            if (array != null)
            {
                if (schema["minItems"] != null && array.Count < schema["minItems"].Value<int>())
                {
                    error = path + " has fewer items than minItems=" + schema["minItems"].ToString(Formatting.None) + ".";
                    return false;
                }
                if (schema["maxItems"] != null && array.Count > schema["maxItems"].Value<int>())
                {
                    error = path + " has more items than maxItems=" + schema["maxItems"].ToString(Formatting.None) + ".";
                    return false;
                }
                var itemSchema = schema["items"] as JObject;
                if (itemSchema != null)
                {
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (!ValidateValue(array[i], itemSchema, path + "[" + i + "]", applyDefaults, out error)) return false;
                    }
                }
            }

            var obj = value as JObject;
            if (obj != null)
            {
                var properties = schema["properties"] as JObject ?? new JObject();
                if (applyDefaults)
                {
                    foreach (var property in properties.Properties())
                    {
                        var propertySchema = property.Value as JObject;
                        if (obj[property.Name] == null && propertySchema != null && propertySchema["default"] != null)
                        {
                            obj[property.Name] = propertySchema["default"].DeepClone();
                        }
                    }
                }
                foreach (var required in (schema["required"] as JArray ?? new JArray()).Values<string>())
                {
                    if (obj[required] == null)
                    {
                        error = path + "." + required + " is required.";
                        return false;
                    }
                }
                if (schema["additionalProperties"] != null && schema["additionalProperties"].Type == JTokenType.Boolean && !schema["additionalProperties"].Value<bool>())
                {
                    var unknown = obj.Properties().FirstOrDefault(property => properties[property.Name] == null);
                    if (unknown != null)
                    {
                        error = path + " contains unsupported property " + unknown.Name + ".";
                        return false;
                    }
                }
                foreach (var property in obj.Properties())
                {
                    var childSchema = properties[property.Name] as JObject;
                    if (childSchema == null) continue;
                    if (!ValidateValue(property.Value, childSchema, path + "." + property.Name, applyDefaults, out error)) return false;
                }
            }
            return true;
        }

        private static bool MatchesDiscriminator(JToken value, JObject schema)
        {
            var obj = value as JObject;
            var properties = schema == null ? null : schema["properties"] as JObject;
            if (obj == null || properties == null) return false;
            foreach (var property in properties.Properties())
            {
                var actual = obj[property.Name];
                var propertySchema = property.Value as JObject;
                if (actual == null || propertySchema == null) continue;
                var constant = propertySchema["const"];
                if (constant != null && JToken.DeepEquals(actual, constant)) return true;
                var allowed = propertySchema["enum"] as JArray;
                if (allowed != null && allowed.Count == 1 && JToken.DeepEquals(actual, allowed[0])) return true;
            }
            return false;
        }

        private static int AlternativeMatchScore(JToken value, JObject schema)
        {
            var obj = value as JObject;
            var properties = schema == null ? null : schema["properties"] as JObject;
            if (obj == null || properties == null) return 0;
            var score = 0;
            foreach (var actual in obj.Properties())
            {
                var propertySchema = properties[actual.Name] as JObject;
                if (propertySchema == null)
                {
                    score--;
                    continue;
                }
                score += 2;
                var constant = propertySchema["const"];
                if (constant != null) score += JToken.DeepEquals(actual.Value, constant) ? 20 : -20;
                var allowed = propertySchema["enum"] as JArray;
                if (allowed != null && allowed.Count == 1) score += JToken.DeepEquals(actual.Value, allowed[0]) ? 20 : -20;
            }
            return score;
        }

        private static void CopyValidatedValue(JToken target, JToken source)
        {
            var targetObject = target as JObject;
            var sourceObject = source as JObject;
            if (targetObject != null && sourceObject != null)
            {
                targetObject.RemoveAll();
                foreach (var property in sourceObject.Properties()) targetObject.Add(property.Name, property.Value.DeepClone());
                return;
            }

            var targetArray = target as JArray;
            var sourceArray = source as JArray;
            if (targetArray != null && sourceArray != null)
            {
                targetArray.RemoveAll();
                foreach (var item in sourceArray) targetArray.Add(item.DeepClone());
            }
        }

        private static bool MatchesType(JToken value, JToken typeToken)
        {
            if (typeToken == null) return true;
            var types = typeToken.Type == JTokenType.Array
                ? ((JArray)typeToken).Where(item =>
                    item != null && item.Type == JTokenType.String)
                    .Select(item => (string)item)
                : typeToken.Type == JTokenType.String
                    ? new[] { (string)typeToken }
                    : new string[0];
            foreach (var type in types)
            {
                if (string.Equals(type, "null", StringComparison.OrdinalIgnoreCase) && (value == null || value.Type == JTokenType.Null)) return true;
                if (value == null) continue;
                if (string.Equals(type, "object", StringComparison.OrdinalIgnoreCase) && value.Type == JTokenType.Object) return true;
                if (string.Equals(type, "array", StringComparison.OrdinalIgnoreCase) && value.Type == JTokenType.Array) return true;
                if (string.Equals(type, "string", StringComparison.OrdinalIgnoreCase) && value.Type == JTokenType.String) return true;
                if (string.Equals(type, "boolean", StringComparison.OrdinalIgnoreCase) && value.Type == JTokenType.Boolean) return true;
                if (string.Equals(type, "integer", StringComparison.OrdinalIgnoreCase) && value.Type == JTokenType.Integer) return true;
                if (string.Equals(type, "number", StringComparison.OrdinalIgnoreCase) && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)) return true;
            }
            return false;
        }

        private static bool HasValidType(JToken typeToken)
        {
            if (typeToken == null) return false;
            var array = typeToken as JArray;
            if (array != null && array.Any(item =>
                    item == null || item.Type != JTokenType.String)) return false;
            var types = array != null
                ? array.Select(item => (string)item).ToArray()
                : new[] { typeToken.Type == JTokenType.String
                    ? (string)typeToken : null };
            return types.Length > 0 &&
                types.Distinct(StringComparer.OrdinalIgnoreCase).Count() == types.Length &&
                types.All(type =>
                string.Equals(type, "null", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "object", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "array", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "string", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "boolean", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "integer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "number", StringComparison.OrdinalIgnoreCase));
        }

        private static bool ValidateSchemaNode(JObject node, string path, out string error)
        {
            error = null;
            if (node == null)
            {
                error = path + " must be a schema object.";
                return false;
            }

            var unsupported = node.Properties().FirstOrDefault(property => !SupportedSchemaKeywords.Contains(property.Name));
            if (unsupported != null)
            {
                error = path + " contains unsupported schema keyword " + unsupported.Name + ".";
                return false;
            }
            var description = node["description"];
            if (description != null && description.Type != JTokenType.String)
            {
                error = path + ".description must be a JSON string.";
                return false;
            }

            var type = node["type"];
            if (type != null && !HasValidType(type))
            {
                error = path + ".type is invalid.";
                return false;
            }

            var anyOfToken = node["anyOf"];
            if (anyOfToken != null)
            {
                var alternatives = anyOfToken as JArray;
                if (alternatives == null || alternatives.Count == 0 || alternatives.Any(item => !(item is JObject)))
                {
                    error = path + ".anyOf must be a non-empty array of schema objects.";
                    return false;
                }
                for (var i = 0; i < alternatives.Count; i++)
                {
                    if (!ValidateSchemaNode((JObject)alternatives[i], path + ".anyOf[" + i + "]", out error)) return false;
                }
            }

            var propertiesToken = node["properties"];
            if (propertiesToken != null && !(propertiesToken is JObject))
            {
                error = path + ".properties must be an object.";
                return false;
            }
            var properties = propertiesToken as JObject;
            if (properties != null)
            {
                var ambiguousProperty = properties.Properties()
                    .GroupBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(group => group.Count() > 1);
                if (ambiguousProperty != null)
                {
                    error = path + ".properties contains names that differ only by case: " + ambiguousProperty.Key + ".";
                    return false;
                }
                foreach (var property in properties.Properties())
                {
                    var propertySchema = property.Value as JObject;
                    if (propertySchema == null || !ValidateSchemaNode(propertySchema, path + ".properties." + property.Name, out error))
                    {
                        if (error == null) error = path + ".properties." + property.Name + " must be a schema object.";
                        return false;
                    }
                }
            }

            var requiredToken = node["required"];
            if (requiredToken != null)
            {
                var required = requiredToken as JArray;
                if (required == null || required.Any(item => item.Type != JTokenType.String))
                {
                    error = path + ".required must be an array of property names.";
                    return false;
                }
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in required.Values<string>())
                {
                    if (!names.Add(name))
                    {
                        error = path + ".required contains duplicate property " + name + ".";
                        return false;
                    }
                    if (properties != null && properties[name] == null)
                    {
                        error = path + ".required references unknown property " + name + ".";
                        return false;
                    }
                }
            }

            var additionalProperties = node["additionalProperties"];
            if (additionalProperties != null &&
                (additionalProperties.Type != JTokenType.Boolean || additionalProperties.Value<bool>()))
            {
                error = path + ".additionalProperties must be false when declared.";
                return false;
            }

            if (HasRequiredOnlyAlternatives(node))
            {
                if (!ContainsType(type, "object") || properties == null ||
                    additionalProperties == null || additionalProperties.Type != JTokenType.Boolean ||
                    additionalProperties.Value<bool>())
                {
                    error = path + ".anyOf required-only alternatives need a closed parent object with properties.";
                    return false;
                }
                foreach (var alternative in ((JArray)node["anyOf"]).OfType<JObject>())
                foreach (var name in ((JArray)alternative["required"]).Values<string>())
                {
                    if (properties[name] == null)
                    {
                        error = path + ".anyOf.required references unknown parent property " + name + ".";
                        return false;
                    }
                }
            }

            if (ContainsType(type, "array"))
            {
                var items = node["items"] as JObject;
                if (items == null)
                {
                    error = path + ".items is required for arrays.";
                    return false;
                }
                if (!ValidateSchemaNode(items, path + ".items", out error)) return false;
            }

            var enumToken = node["enum"];
            if (enumToken != null)
            {
                var values = enumToken as JArray;
                if (values == null || values.Count == 0)
                {
                    error = path + ".enum must be a non-empty array.";
                    return false;
                }
                if (type != null && values.Any(value => !MatchesType(value, type)))
                {
                    error = path + ".enum contains a value with the wrong JSON type.";
                    return false;
                }
                for (var i = 0; i < values.Count; i++)
                {
                    if (values.Take(i).Any(value => JToken.DeepEquals(value, values[i])))
                    {
                        error = path + ".enum contains duplicate values.";
                        return false;
                    }
                }
            }

            var constant = node["const"];
            if (constant != null && type != null && !MatchesType(constant, type))
            {
                error = path + ".const has the wrong JSON type.";
                return false;
            }
            if (constant != null && enumToken is JArray && !((JArray)enumToken).Any(value => JToken.DeepEquals(value, constant)))
            {
                error = path + ".const is not present in enum.";
                return false;
            }

            double minimum;
            double maximum;
            if (!TryReadFiniteNumber(node["minimum"], out minimum))
            {
                error = path + ".minimum must be a finite JSON number.";
                return false;
            }
            if (!TryReadFiniteNumber(node["maximum"], out maximum))
            {
                error = path + ".maximum must be a finite JSON number.";
                return false;
            }
            if (node["minimum"] != null && node["maximum"] != null && minimum > maximum)
            {
                error = path + ".minimum must not exceed maximum.";
                return false;
            }

            int minLength;
            int maxLength;
            int minItems;
            int maxItems;
            if (!TryReadNonNegativeInt(node["minLength"], out minLength) ||
                !TryReadNonNegativeInt(node["maxLength"], out maxLength) ||
                !TryReadNonNegativeInt(node["minItems"], out minItems) ||
                !TryReadNonNegativeInt(node["maxItems"], out maxItems))
            {
                error = path + " length and item limits must be non-negative JSON integers.";
                return false;
            }
            if (node["minLength"] != null && node["maxLength"] != null && minLength > maxLength)
            {
                error = path + ".minLength must not exceed maxLength.";
                return false;
            }
            if (node["minItems"] != null && node["maxItems"] != null && minItems > maxItems)
            {
                error = path + ".minItems must not exceed maxItems.";
                return false;
            }

            var patternToken = node["pattern"];
            if (patternToken != null)
            {
                if (patternToken.Type != JTokenType.String || string.IsNullOrEmpty((string)patternToken) ||
                    ((string)patternToken).Length > 512 || type != null && !ContainsType(type, "string"))
                {
                    error = path + ".pattern must be a non-empty bounded string constraint for a string type.";
                    return false;
                }
                try
                {
                    new Regex((string)patternToken, RegexOptions.CultureInvariant,
                        TimeSpan.FromMilliseconds(100));
                }
                catch (ArgumentException ex)
                {
                    error = path + ".pattern is invalid: " + ex.Message;
                    return false;
                }
            }

            var defaultValue = node["default"];
            if (defaultValue != null)
            {
                string defaultError;
                if (!ValidateValue(defaultValue.DeepClone(), node, path + ".default", false, out defaultError))
                {
                    error = path + ".default is invalid: " + defaultError;
                    return false;
                }
            }
            return true;
        }

        private static bool TryReadFiniteNumber(JToken token, out double value)
        {
            value = 0;
            if (token == null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            try
            {
                value = token.Value<double>();
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            catch (Exception ex) when (ex is FormatException || ex is OverflowException || ex is InvalidCastException)
            {
                return false;
            }
        }

        private static bool TryReadNonNegativeInt(JToken token, out int value)
        {
            value = 0;
            if (token == null) return true;
            if (token.Type != JTokenType.Integer) return false;
            try
            {
                value = token.Value<int>();
                return value >= 0;
            }
            catch (Exception ex) when (ex is FormatException || ex is OverflowException || ex is InvalidCastException)
            {
                return false;
            }
        }

        private static bool ContainsType(JToken typeToken, string expected)
        {
            if (typeToken == null) return false;
            if (typeToken.Type == JTokenType.String)
            {
                return string.Equals((string)typeToken, expected, StringComparison.OrdinalIgnoreCase);
            }
            var types = typeToken as JArray;
            return types != null && types.Any(type =>
                type.Type == JTokenType.String &&
                string.Equals((string)type, expected, StringComparison.OrdinalIgnoreCase));
        }

        private static void MakeObjectSchemasStrict(JObject schema)
        {
            VisitSchemaNodes(schema, node =>
            {
                if (ContainsType(node["type"], "object"))
                {
                    var properties = node["properties"] as JObject ?? new JObject();
                    node["properties"] = properties;
                    node["required"] = new JArray(properties.Properties().Select(property => property.Name));
                    node["additionalProperties"] = false;
                }
            });
        }

        private static void CollapseObjectAnyOfConstraints(JObject schema)
        {
            VisitSchemaNodes(schema, node =>
            {
                if (ContainsType(node["type"], "object") && node["anyOf"] is JArray &&
                    !HasRequiredOnlyAlternatives(node))
                {
                    // Runtime validation treats anyOf branches as complete alternatives. Keep the
                    // structured-output schema equivalent: a strict parent object with the union of
                    // branch properties would otherwise require fields that every branch forbids.
                    node.Remove("type");
                    node.Remove("properties");
                    node.Remove("required");
                    node.Remove("additionalProperties");
                }
            });
        }

        private static bool HasRequiredOnlyAlternatives(JObject schema)
        {
            var alternatives = schema["anyOf"] as JArray;
            return alternatives != null && alternatives.Count > 0 &&
                alternatives.All(item => item is JObject && ((JObject)item).Count == 1 &&
                    item["required"] is JArray);
        }

        // Requirement fragments constrain the shared closed object. Complete
        // alternatives retain their existing branch-owned properties/defaults.
        // Normalization and strict projection need the expanded alternatives.
        private static IEnumerable<JObject> EffectiveAlternatives(JObject schema)
        {
            var shared = HasRequiredOnlyAlternatives(schema);
            foreach (var alternative in ((JArray)schema["anyOf"]).OfType<JObject>())
            {
                if (!shared)
                {
                    yield return alternative;
                    continue;
                }
                var expanded = (JObject)schema.DeepClone();
                expanded.Remove("anyOf");
                expanded["required"] = new JArray(
                    (schema["required"] as JArray ?? new JArray()).Values<string>()
                        .Concat(((JArray)alternative["required"]).Values<string>())
                        .Distinct(StringComparer.Ordinal));
                yield return expanded;
            }
        }

        private static void MakeOptionalPropertiesNullable(JObject schema)
        {
            VisitSchemaNodes(schema, node =>
            {
                if (ContainsType(node["type"], "object"))
                {
                    var properties = node["properties"] as JObject ?? new JObject();
                    var required = new HashSet<string>(
                        (node["required"] as JArray ?? new JArray()).Values<string>(),
                        StringComparer.Ordinal);
                    foreach (var property in properties.Properties())
                    {
                        var propertySchema = property.Value as JObject;
                        if (propertySchema != null && !required.Contains(property.Name)) MakeNullable(propertySchema);
                    }
                }
            });
        }

        private static void MakeNullable(JObject schema)
        {
            if (schema == null) return;
            var type = schema["type"];
            if (type != null && !ContainsType(type, "null"))
            {
                schema["type"] = type.Type == JTokenType.Array
                    ? new JArray(((JArray)type).Select(item => item.DeepClone()).Concat(new[] { new JValue("null") }))
                    : new JArray(type.DeepClone(), "null");
            }
            else if (type == null && schema["anyOf"] is JArray)
            {
                var alternatives = (JArray)schema["anyOf"];
                if (!alternatives.OfType<JObject>().Any(item => ContainsType(item["type"], "null")))
                {
                    alternatives.Add(new JObject { ["type"] = "null" });
                }
            }

            var enumValues = schema["enum"] as JArray;
            if (enumValues != null && !enumValues.Any(item => item.Type == JTokenType.Null))
            {
                enumValues.Add(JValue.CreateNull());
            }
        }

        private static bool IsPlumbingShapedArgument(string name)
        {
            return HasPlumbingNameOrSuffix(name, "id") ||
                HasPlumbingNameOrSuffix(name, "uri") ||
                HasPlumbingNameOrSuffix(name, "revision") ||
                HasPlumbingNameOrSuffix(name, "cursor") ||
                HasPlumbingNameOrSuffix(name, "offset") ||
                HasPlumbingNameOrSuffix(name, "etag") ||
                HasPlumbingNameOrSuffix(name, "token") ||
                HasPlumbingNameOrSuffix(name, "guard") ||
                HasPlumbingNameOrSuffix(name, "hash") ||
                HasPlumbingNameOrSuffix(name, "sha256");
        }

        private static bool HasPlumbingNameOrSuffix(
            string name, string suffix)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (string.Equals(name, suffix,
                    StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("_" + suffix,
                    StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("-" + suffix,
                    StringComparison.OrdinalIgnoreCase)) return true;
            var start = name.Length - suffix.Length;
            return start > 0 && char.IsUpper(name[start]) &&
                string.Equals(name.Substring(start), suffix,
                    StringComparison.OrdinalIgnoreCase);
        }

    }
}
