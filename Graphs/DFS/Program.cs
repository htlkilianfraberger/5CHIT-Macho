using TreeNode = Node.Node;

// Der Baum aus dem Wikipedia-Beispiel. Die Kinder stehen von links nach rechts.
var nodes = Enumerable.Range(1, 12).ToDictionary(
    value => value,
    value => new TreeNode { Value = value.ToString() });

Connect(1, 2, 7, 8);
Connect(2, 3, 6);
Connect(3, 4, 5);
Connect(8, 9, 12);
Connect(9, 10, 11);

var order = DepthFirstSearch.Traverse(nodes[1]);
Console.WriteLine($"DFS: {string.Join(" -> ", order.Select(node => node.Value))}");

void Connect(int parent, params int[] children)
{
    foreach (var child in children)
    {
        nodes[parent].Edges.Add(nodes[child]);
    }
}

