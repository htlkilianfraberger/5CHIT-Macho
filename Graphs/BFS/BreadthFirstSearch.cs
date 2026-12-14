using TreeNode = Node.Node;

public static class BreadthFirstSearch
{
    public static IReadOnlyList<TreeNode> Traverse(TreeNode root)
    {
        var visited = new HashSet<TreeNode> { root };
        var queue = new Queue<TreeNode>();
        var order = new List<TreeNode>();

        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            order.Add(node);

            foreach (var neighbor in node.Edges)
            {
                if (visited.Add(neighbor))
                {
                    queue.Enqueue(neighbor);
                }
            }
        }

        return order;
    }
}
