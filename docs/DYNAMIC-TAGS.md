# 自定义标签与 JavaScript 分组

打开背包的 **Sort → 自定义标签**。新建「工具」后，在静态成员框中输入物品 ID，每行一个，例如：

```text
machete
titaniummachete
```

要让新物品也能自动入组，可以给同一个标签添加 JavaScript。**静态成员先匹配**，命中 ID 的物品直接入组。其他物品由脚本的布尔返回值决定。以下示例都可作为脚本函数体粘贴。

## 工具与材料

「动态工具」要求有切割或捶打性质，且配方用途仅为工具。

```js
return (quality("cutting") || quality("hammering"))
    && role("tool")
    && !role("material");
```

「动态材料」要求至少一种制作性质，且配方用途仅为材料。

```js
return hasQuality() && role("material") && !role("tool");
```

用途来自已加载的固体配方输入。`role("material")` 表示至少一个匹配槽位会销毁该物品，`role("tool")` 表示至少一个匹配槽位保留该物品。保留型工具也可能损失耐久。两种用途都具备的物品会被上述两个脚本排除。

## 引用与分支

先创建需要引用的标签或具名 `Group` 规则，再保存整套方案。例如，下列脚本先检查「排除」，然后检查「工具」和「备用材料」。

```js
if (group("排除")) {
    return false;
}
return group("工具") || group("备用材料");
```

要在两条动态路径中选择一条，可以按条件返回已启用规则或其他分组的结果。

```js
if (group("工具") === true) {
    return rule("工作台用品");
} else {
    return ruleGroup("材料优先级", "可用材料");
}
```

| 调用 | 对当前物品的判断 |
| --- | --- |
| `quality("cutting")`、`hasQuality()` | 是否具有指定制作性质、是否有任意制作性质 |
| `role("tool")`、`role("material")` | 是否有对应配方用途 |
| `tag("material")` | 是否具有物品定义中的原版或模组标签 |
| `group("工具")` | 是否命中本方案中同名自定义标签的静态成员或脚本 |
| `rule("工作台用品")` | 是否命中该具名 `Group` 排序规则的任意分组 |
| `ruleGroup("材料优先级", "可用材料")` | 是否命中指定规则中的指定分组 |
| `matches("Category", "medical")` | 按[规则字段表](<RULE-JSON.md>)匹配。也可以使用 `Liquid`、`HasAmmo` 等字段 |

脚本使用 JavaScript 布尔语法。每条执行路径都要 `return` 一个布尔值。可使用 `if/else`、`!`、`&&`、`||`、`===`、`!==`、`?:`，也可用 `const` 或 `let` 定义带布尔初值的局部变量。上述函数的参数使用固定字符串。保存时检查语法、分组名称及循环引用，执行时按分支和短路运算取值。

## 保存与复用

在 **自定义规则** 页，可以选择原版标签和自定义标签，按命中优先级排列；也可以用 JavaScript 定义命中条件。新规则可在 **规则优先级** 页继续移动。点 **保存更改** 将所有页面的草稿一起写入。规则、标签与缓存作用于当前 `SortProfile`，外部 Mod 通过相同的排序 API 使用这些结果。

启用的规则仍然一条一个 JSON。分组可写成 `{"name":"切割工具","script":"return quality('cutting') && role('tool');"}`。自定义标签的定义文件为 `rules/tags/definitions.json`。静态名单与可选的脚本共用一个标签名。

```json
{
  "工具": ["machete", "titaniummachete"],
  "工作用品": {
    "itemIds": ["my_mod.special_tool"],
    "script": "return group('工具') || (quality('hammering') && role('tool'));"
  }
}
```

动态分组在首次用到时求值并缓存。修改后保存会生成新的方案和缓存。依赖液体、弹药等实例状态的条件按物品快照缓存，以便刷新时区分同 ID 物品的实际状态。退出游戏后，缓存随进程释放。
