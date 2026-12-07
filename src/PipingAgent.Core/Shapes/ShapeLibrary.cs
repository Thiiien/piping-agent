using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PipingAgent.Core.Equipment;
using PipingAgent.Core.Ir.Json;

namespace PipingAgent.Core.Shapes
{
    /// <summary>Định nghĩa khuôn hình học tham số khai báo bằng JSON cho phụ kiện đường ống (ADR-0019 & ADR-0055).</summary>
    public sealed class ShapeRecipe
    {
        [JsonRequired]
        public string SchemaVersion { get; set; } = CoreInfo.ShapeSchemaVersion;

        [JsonRequired]
        public string Id { get; set; } = string.Empty;

        public string? Title { get; set; }

        public string Kind { get; set; } = "component";

        public List<ShapeParam> Params { get; set; } = new List<ShapeParam>();

        public List<ShapePrimitiveDef> Primitives { get; set; } = new List<ShapePrimitiveDef>();

        public List<ShapePortDef> Ports { get; set; } = new List<ShapePortDef>();

        [JsonIgnore]
        public string Layer { get; set; } = "default";
    }

    public sealed class ShapeParam
    {
        [JsonRequired]
        public string Name { get; set; } = string.Empty;

        /// <summary>Nguồn giá trị: <c>dim:KEY</c>, <c>od</c>, <c>dn</c>, <c>length</c>, <c>default</c>.</summary>
        public string From { get; set; } = "default";

        public double? Default { get; set; }
    }

    public sealed class ShapePrimitiveDef
    {
        /// <summary><c>cylinder</c>, <c>cone</c>, <c>box</c>, <c>sphere</c>, <c>ring</c>.</summary>
        [JsonRequired]
        public string Shape { get; set; } = "cylinder";

        /// <summary>Phép toán Boole: <c>unite</c> (mặc định) hoặc <c>subtract</c>.</summary>
        public string Op { get; set; } = "unite";

        /// <summary>Trục định hướng cục bộ: <c>x</c>, <c>y</c>, <c>z</c>. Mặc định <c>x</c> (dọc tuyến ống).</summary>
        public string Axis { get; set; } = "x";

        public Expr Diameter { get; set; }

        public Expr TopDiameter { get; set; }

        public Expr TubeDiameter { get; set; }

        public Expr Length { get; set; }

        public List<Expr>? Size { get; set; }

        public List<Expr>? Center { get; set; }
    }

    public sealed class ShapePortDef
    {
        [JsonRequired]
        public string Name { get; set; } = string.Empty;

        public List<Expr> At { get; set; } = new List<Expr>();

        /// <summary><c>+x</c>, <c>-x</c>, <c>+y</c>, <c>-y</c>, <c>+z</c>, <c>-z</c>.</summary>
        public string Direction { get; set; } = "+x";

        public string Kind { get; set; } = "end";
    }

    /// <summary>Kho quản lý các khuôn hình học tham số khai báo bằng JSON (đa tầng).</summary>
    public sealed class ShapeLibrary
    {
        public static readonly string[] SupportedShapes = { "cylinder", "cone", "box", "sphere", "ring" };
        private static readonly JsonSerializerOptions Options = IrJson.CreateOptions(indented: true);

        private readonly Dictionary<string, ShapeRecipe> _recipes = new Dictionary<string, ShapeRecipe>(StringComparer.OrdinalIgnoreCase);

        public List<string> Errors { get; } = new List<string>();

        public IReadOnlyCollection<ShapeRecipe> Recipes => _recipes.Values.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToList();

        public ShapeRecipe? Find(string? id) => !string.IsNullOrWhiteSpace(id) && _recipes.TryGetValue(id!.Trim(), out var r) ? r : null;

        public bool Has(string? id) => Find(id) != null;

        public ShapeRecipe? AddJson(string json, string layer = "default", string source = "shape.json")
        {
            ShapeRecipe? recipe;
            try
            {
                recipe = JsonSerializer.Deserialize<ShapeRecipe>(json, Options);
            }
            catch (JsonException ex)
            {
                Errors.Add($"{source} ({ex.Path ?? "$"}): {ex.Message}");
                return null;
            }

            if (recipe == null || string.IsNullOrWhiteSpace(recipe.Id))
            {
                Errors.Add($"{source}: thiếu id cho ShapeRecipe.");
                return null;
            }

            if (recipe.SchemaVersion != CoreInfo.ShapeSchemaVersion)
            {
                Errors.Add($"{source}: phiên bản '{recipe.SchemaVersion}' không hỗ trợ.");
                return null;
            }

            foreach (var p in recipe.Primitives)
            {
                if (Array.IndexOf(SupportedShapes, p.Shape?.ToLowerInvariant() ?? string.Empty) < 0)
                {
                    Errors.Add($"{source} ({recipe.Id}): khối '{p.Shape}' không hỗ trợ.");
                    return null;
                }
            }

            recipe.Layer = layer;
            _recipes[recipe.Id.Trim()] = recipe;
            return recipe;
        }

        public static IReadOnlyDictionary<string, double> BindParams(
            ShapeRecipe recipe,
            int dn,
            double od,
            double length,
            IReadOnlyDictionary<string, double>? dims)
        {
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["dn"] = dn,
                ["od"] = od,
                ["length"] = length,
            };

            if (dims != null)
            {
                foreach (var kv in dims)
                {
                    values[kv.Key] = kv.Value;
                }
            }

            foreach (var p in recipe.Params)
            {
                if (string.IsNullOrWhiteSpace(p.Name)) continue;
                var from = p.From?.Trim() ?? "default";
                if (from.Equals("dn", StringComparison.OrdinalIgnoreCase))
                {
                    values[p.Name] = dn;
                }
                else if (from.Equals("od", StringComparison.OrdinalIgnoreCase))
                {
                    values[p.Name] = od;
                }
                else if (from.Equals("length", StringComparison.OrdinalIgnoreCase))
                {
                    values[p.Name] = length;
                }
                else if (from.StartsWith("dim:", StringComparison.OrdinalIgnoreCase))
                {
                    var key = from.Substring(4).Trim();
                    if (dims != null && dims.TryGetValue(key, out var dv)) values[p.Name] = dv;
                    else if (p.Default.HasValue) values[p.Name] = p.Default.Value;
                }
                else if (p.Default.HasValue && !values.ContainsKey(p.Name))
                {
                    values[p.Name] = p.Default.Value;
                }
            }

            return values;
        }
    }
}
