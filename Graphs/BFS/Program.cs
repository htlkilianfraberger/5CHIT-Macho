using TreeNode = Node.Node;

// Der Baum aus der BFS-Abbildung. Die Kinder stehen von links nach rechts.
var nodes = "abcdefgh".ToDictionary(
    label => label,
    label => new TreeNode { Value = label.ToString() });

Connect('a', 'b', 'c');
Connect('b', 'd', 'e');
Connect('c', 'f', 'g');
Connect('e', 'h');

var order = BreadthFirstSearch.Traverse(nodes['a']);
Console.WriteLine($"BFS: {string.Join(" -> ", order.Select(node => node.Value))}");

void Connect(char parent, params char[] children)
{
    foreach (var child in children)
    {
        nodes[parent].Edges.Add(nodes[child]);
    }
}
