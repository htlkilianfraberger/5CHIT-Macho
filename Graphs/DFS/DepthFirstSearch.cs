using TreeNode = Node.Node;

public static class DepthFirstSearch
{
    public static IReadOnlyList<TreeNode> Traverse(TreeNode root)
    {
        var visited = new HashSet<TreeNode>();
        var order = new List<TreeNode>();

        Visit(root);
        return order;

        void Visit(TreeNode node)
        {
            if (!visited.Add(node))
            {
                return;
            }

            order.Add(node);

            foreach (var neighbor in node.Edges)
            {
                Visit(neighbor);
            }
        }
    }
}
