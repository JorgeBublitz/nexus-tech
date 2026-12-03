namespace ApiLoja;

public record Produto(int Id, string Nome, decimal Preco, int Estoque);
public record ProdutoDto(string Nome, decimal Preco, int Estoque);
public record ItemPedidoDto(int ProdutoId, int Quantidade);
public record ItemPedido(int ProdutoId, string NomeProduto, int Quantidade, decimal PrecoUnitario);
public record Pedido(int Id, DateTime CriadoEm, List<ItemPedido> Itens, decimal Total);

/// <summary>
/// Domínio da loja: catálogo de produtos e pedidos em memória, com sincronização thread-safe.
/// </summary>
public class Loja
{
    private readonly object _sync = new();
    private readonly List<Produto> _produtos = [];
    private readonly List<Pedido> _pedidos = [];
    private int _proximoIdProduto = 1;
    private int _proximoIdPedido = 1;

    public IReadOnlyList<Produto> Produtos
    {
        get { lock (_sync) { return [.. _produtos]; } }
    }

    public IReadOnlyList<Pedido> Pedidos
    {
        get { lock (_sync) { return [.. _pedidos]; } }
    }

    public Produto? BuscarProduto(int id)
    {
        lock (_sync)
        {
            return _produtos.FirstOrDefault(p => p.Id == id);
        }
    }

    public Produto AdicionarProduto(string nome, decimal preco, int estoque)
    {
        lock (_sync)
        {
            var produto = new Produto(_proximoIdProduto++, nome, preco, estoque);
            _produtos.Add(produto);
            return produto;
        }
    }

    public Produto? AtualizarProduto(int id, string nome, decimal preco, int estoque)
    {
        lock (_sync)
        {
            var index = _produtos.FindIndex(p => p.Id == id);
            if (index < 0) return null;

            var atualizado = _produtos[index] with { Nome = nome, Preco = preco, Estoque = estoque };
            _produtos[index] = atualizado;
            return atualizado;
        }
    }

    public bool RemoverProduto(int id)
    {
        lock (_sync)
        {
            var index = _produtos.FindIndex(p => p.Id == id);
            if (index < 0) return false;

            _produtos.RemoveAt(index);
            return true;
        }
    }

    /// <summary>
    /// Valida existência e estoque agregado (incluindo IDs repetidos no mesmo pedido);
    /// em sucesso cria o pedido e decrementa estoque de forma atômica.
    /// </summary>
    public (Pedido? pedido, string? erro) CriarPedido(IReadOnlyList<ItemPedidoDto> itens)
    {
        if (itens.Count == 0)
            return (null, "O pedido deve conter ao menos um item.");

        lock (_sync)
        {
            var quantidadePorProduto = new Dictionary<int, int>();
            var itensPedido = new List<ItemPedido>();

            foreach (var item in itens)
            {
                var produto = _produtos.FirstOrDefault(p => p.Id == item.ProdutoId);
                if (produto is null)
                    return (null, $"Produto {item.ProdutoId} não encontrado.");
                if (item.Quantidade <= 0)
                    return (null, $"Quantidade inválida para o produto {produto.Nome}.");

                var acumulado = quantidadePorProduto.GetValueOrDefault(produto.Id) + item.Quantidade;
                if (acumulado > produto.Estoque)
                    return (null, $"Estoque insuficiente para o produto {produto.Nome}.");

                quantidadePorProduto[produto.Id] = acumulado;
                itensPedido.Add(new ItemPedido(produto.Id, produto.Nome, item.Quantidade, produto.Preco));
            }

            foreach (var (produtoId, totalReservado) in quantidadePorProduto)
            {
                var index = _produtos.FindIndex(p => p.Id == produtoId);
                var produto = _produtos[index];
                _produtos[index] = produto with { Estoque = produto.Estoque - totalReservado };
            }

            var pedido = new Pedido(
                _proximoIdPedido++,
                DateTime.UtcNow,
                itensPedido,
                itensPedido.Sum(i => i.Quantidade * i.PrecoUnitario));
            _pedidos.Add(pedido);

            return (pedido, null);
        }
    }
}
