# Arven 0.1.0-dev 语言说明

源码后缀为 .arven。源文件使用 UTF-8；标识符采用 ASCII 字母、数字与下划线，首字符不能是数字。注释以 // 开始，到行尾结束。语句用分号结束，块用花括号。

## 类型和值

| 类型 | 含义 |
|---|---|
| int | 有符号 64 位整数，范围 −9223372036854775808 到 9223372036854775807 |
| bool | true 或 false |
| string | UTF-8 文本值，源码字面量可直接写中文 |
| void | 函数不返回值；不能用作变量值 |

没有隐式数字转换和真假值转换。整数写十进制；超出范围的字面量在前端报错。算术溢出、除零和其它运行时算术错误沿用 Blood 的检查行为，不视为合法整数结果。

字符串使用双引号，支持 \n、\r、\t、\\、\"。$ 是普通字符，Arven 不进行字符串插值。

    fn main() {
        let greeting: string = "你好，Arven";
        let price = "$42";
        print(greeting);
        print(price);
    }

首版没有顶层变量。

## 变量和作用域

    fn count() -> int {
        let step = 2;
        var value: int = 0;
        value = value + step;
        return value;
    }

let 绑定不可重新赋值，var 允许赋值。局部变量可以省略类型，由初始化值推导。参数不可赋值。每个块建立作用域，离开块后局部变量不可见；首版禁止遮蔽仍可见的同名绑定，以减少歧义。

## 函数和返回

    fn add(a: int, b: int) -> int {
        return a + b;
    }

    fn main() {
        print("Hello, Arven!");
    }

参数必须注明类型。省略返回类型表示 void。返回非 void 的函数必须在所有正常路径上显式 return；没有隐式尾表达式返回。可以调用后面声明的函数，也可以递归。

main 是可选的程序入口；存在时必须无参数并返回 void。只含函数和测试的文件也可用于 check 与 test。

内置 print(value: string) 输出文本和换行，返回 void。它可以被普通函数调用，编译器会传播所需的 Blood 标准输出服务。首版没有字符串拼接、数字格式化或文件 API。

## 表达式

从高到低的运算优先级如下；圆括号可以改变分组：

| 运算 | 适用类型 |
|---|---|
| 函数调用 | 按函数签名 |
| 一元 -、! | int、bool |
| *、/、% | int |
| +、- | int |
| <、<=、>、>= | int |
| ==、!= | 两边必须为相同的非 void 类型 |
| && | bool，短路 |
| 逻辑或（两个竖线） | bool，短路 |

不支持位运算、赋值表达式、函数值、隐式调用或运算符重载。独立表达式语句用于函数调用。

## 控制流

    fn absolute(value: int) -> int {
        if value < 0 {
            return -value;
        } else {
            return value;
        }
    }

    fn sum_to(limit: int) -> int {
        var i = 0;
        var total = 0;
        while i <= limit {
            total = total + i;
            i = i + 1;
        }
        return total;
    }

条件必须是 bool。else if 可用于多分支判断。条件外的圆括号可写可不写。首版没有 for、break 或 continue。

## 内置测试

    test "addition is exact" {
        assert add(20, 22) == 42;
    }

测试名在一个源文件中必须唯一。assert 的表达式必须为 bool，只允许写在测试块里；测试块不能使用 return。测试可以调用普通函数。

arven test 运行 Blood VM 测试，arven test --native 运行 Windows 原生测试。两种执行方式覆盖的运行时路径不同；需要验证原生产物时应单独执行原生测试。

测试块内及其调用函数的 print 使用独立的空输出层，输出文本会被丢弃，使同一测试可以在 VM 和原生模式下实际执行。程序入口中的 print 写入标准输出。首版没有检查标准输出内容的测试 API。

## 错误位置与输入限制

前端错误包含文件、行、列和 AV 开头的代码。行列从 1 开始；CRLF 视为一个换行，前端列按 .NET 的 UTF-16 代码单元计算。代码生成记录原始源码映射，供 CLI 关联下游 Blood 诊断。

单个源文件最多 65,536 个 UTF-16 代码单元。嵌套表达式和块有深度上限，避免畸形输入造成栈溢出。源码中的 NUL、未知字符、未结束字符串和不支持的转义会产生诊断。

首版只编译一个文件，不提供模块、数组、浮点数、用户结构体、泛型、class、GC、异步、C ABI 或任意 Blood 源码嵌入。
