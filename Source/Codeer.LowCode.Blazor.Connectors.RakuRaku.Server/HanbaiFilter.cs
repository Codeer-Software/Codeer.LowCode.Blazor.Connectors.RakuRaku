namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 条件の構文木の、読んだ行のメモリでの評価と、レコード参照 API (1 件) で読める条件の見分け。
    /// 楽楽販売は任意の条件を受け付けない (保存済みの絞込み設定の ID だけ) ので、条件は全部メモリで評価する。
    /// 評価は M365 の SharePointFilter の評価の部分の写し。
    /// </summary>
    static class HanbaiFilter
    {
        /// <summary>
        /// 条件の根 (か根の and の直下) にあるキーの列の一致 1 つ (本体の Id での 1 件の読み出しの形) の、レコードの ID。
        /// レコードの ID として表せない値 (小数・0 以下・数でない文字) は false (ふつうの読み出しでメモリで評価する)。
        /// </summary>
        internal static bool TryGetSingleId(HanbaiTableDefinition definition, FilterNode? filter, out string id)
        {
            id = string.Empty;
            if (filter == null) return false;
            var conjuncts = filter is AndNode and ? and.Children : new List<FilterNode> { filter };
            var found = conjuncts.OfType<PredicateNode>().Where(e => e.Column == definition.KeyColumn && e.Operator == PredicateOperator.Equal && e.Value != null).ToList();
            if (found.Count != 1) return false;
            if (!HanbaiValues.TryConvert(HanbaiColumnType.Number, found[0].Value!, out var converted)) return false;
            var number = (decimal)converted;
            if (number != decimal.Truncate(number) || number <= 0 || long.MaxValue < number) return false;
            id = ((long)number).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        /// <summary>
        /// 読んだ行 (列名 → .NET の値) で条件を評価する。3 値の論理 (空の値との比較は不明)。
        /// 文字の一致は大文字・小文字を区別し (序数)、部分一致は区別しない。
        /// </summary>
        internal static bool? Evaluate(FilterNode node, HanbaiTableDefinition definition, Dictionary<string, object?> row)
        {
            switch (node)
            {
                case ConstNode constant:
                    return constant.Value;
                case NotNode not:
                    return !Evaluate(not.Child, definition, row);
                case AndNode and:
                    {
                        bool? result = true;
                        foreach (var child in and.Children)
                        {
                            var value = Evaluate(child, definition, row);
                            if (value == false) return false;
                            if (value == null) result = null;
                        }
                        return result;
                    }
                case OrNode or:
                    {
                        bool? result = false;
                        foreach (var child in or.Children)
                        {
                            var value = Evaluate(child, definition, row);
                            if (value == true) return true;
                            if (value == null) result = null;
                        }
                        return result;
                    }
                case ValuesNode values:
                    return values.Contains(HanbaiValues.ToComparable(row.GetValueOrDefault(values.Column)));
                case PredicateNode predicate:
                    return EvaluatePredicate(predicate, definition, row);
                default:
                    throw new InvalidOperationException("Unexpected condition node: " + node.GetType().Name);
            }
        }

        static bool? EvaluatePredicate(PredicateNode predicate, HanbaiTableDefinition definition, Dictionary<string, object?> row)
        {
            var column = definition.FindColumn(predicate.Column)!;
            var value = row.GetValueOrDefault(predicate.Column);
            switch (predicate.Operator)
            {
                case PredicateOperator.IsNull:
                    return value == null;
                case PredicateOperator.IsNotNull:
                    return value != null;
            }
            if (value == null || predicate.Value == null) return null;
            if (predicate.Operator == PredicateOperator.Like)
            {
                var text = value as string ?? HanbaiValues.KeyText(value);
                var pattern = predicate.Value as string ?? HanbaiValues.KeyText(predicate.Value);
                return text.Contains(pattern, StringComparison.OrdinalIgnoreCase);
            }
            //列の型で表せない値との比較は不明にする
            if (!HanbaiValues.TryConvert(column.Type, predicate.Value, out var right)) return null;
            var compare = HanbaiValues.Compare(value, right);
            return predicate.Operator switch
            {
                PredicateOperator.Equal => compare == 0,
                PredicateOperator.NotEqual => compare != 0,
                PredicateOperator.LessThan => compare < 0,
                PredicateOperator.LessThanOrEqual => compare <= 0,
                PredicateOperator.GreaterThan => compare > 0,
                PredicateOperator.GreaterThanOrEqual => compare >= 0,
                _ => null,
            };
        }
    }
}
