using Xunit;

// L 是全局静态状态，并行用例会互相踩文化设置
[assembly: CollectionBehavior(DisableTestParallelization = true)]
