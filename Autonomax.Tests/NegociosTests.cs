using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Autonomax.Backend.Tests;

public class NegociosTests
{
    [Fact]
    public async Task CrudNegocio_DeveCriarListarAtualizarEExcluirSomenteDoUsuarioAutenticado()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1, nomeNegocio: "Cartazes Franca");
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 2, negocioId: 2, nomeNegocio: "Loja Outro Usuario");

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new NegociosController(db), usuarioId: 1);

        // Post
        var postResult = await controller.PostNegocio(new Negocio { Nome = "Filial Ribeirao", UsuarioId = 999 });
        var created = Assert.IsType<CreatedAtActionResult>(postResult.Result);
        var negocioCriado = Assert.IsType<Negocio>(created.Value);
        Assert.Equal(1, negocioCriado.UsuarioId); // Deve forçar UsuarioId do token

        // GetMeusNegocios (não deve trazer negócio do usuário 2)
        var listaResult = await controller.GetMeusNegocios();
        var meusNegocios = Assert.IsAssignableFrom<IEnumerable<Negocio>>(listaResult.Value).ToList();
        Assert.Equal(2, meusNegocios.Count);
        Assert.DoesNotContain(meusNegocios, n => n.Id == 2);

        // GetNegocio de outro usuário -> NotFound
        var getOutro = await controller.GetNegocio(2);
        Assert.IsType<NotFoundObjectResult>(getOutro.Result);

        // Put com ID divergente -> BadRequest
        var putInvalido = await controller.PutNegocio(negocioCriado.Id, new Negocio { Id = 9999, Nome = "X" });
        Assert.IsType<BadRequestObjectResult>(putInvalido);

        // Put válido
        db.ChangeTracker.Clear();
        var putOk = await controller.PutNegocio(negocioCriado.Id, new Negocio { Id = negocioCriado.Id, Nome = "Filial Atualizada" });
        Assert.IsType<NoContentResult>(putOk);

        var atualizado = await db.Negocios.FindAsync(negocioCriado.Id);
        Assert.Equal("Filial Atualizada", atualizado!.Nome);

        // Delete válido
        var deleteOk = await controller.DeleteNegocio(negocioCriado.Id);
        Assert.IsType<NoContentResult>(deleteOk);
        Assert.Null(await db.Negocios.FindAsync(negocioCriado.Id));
    }

    [Fact]
    public async Task LimparDados_DeveApagarApenasOsDadosDoNegocioAlvoPreservandoOutrasUnidades()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 10, nomeNegocio: "Unidade Limpar");
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 20, nomeNegocio: "Unidade Preservada");

        // Dados na Unidade 10
        db.Clientes.Add(new Cliente { Nome = "Cliente 10", NegocioId = 10 });
        db.Fornecedores.Add(new Fornecedor { Nome = "Fornecedor 10", NegocioId = 10 });
        db.ProdutosServicos.Add(new ProdutoServico { Nome = "Produto 10", Preco = 10m, NegocioId = 10 });
        var t10 = new Transacao { Descricao = "Venda 10", Valor = 100m, Tipo = "Entrada", NegocioId = 10 };
        t10.Itens.Add(new ItemTransacao { Nome = "Produto 10", Quantidade = 1 });
        db.Transacoes.Add(t10);

        // Dados na Unidade 20
        db.Clientes.Add(new Cliente { Nome = "Cliente 20", NegocioId = 20 });
        db.Fornecedores.Add(new Fornecedor { Nome = "Fornecedor 20", NegocioId = 20 });
        db.ProdutosServicos.Add(new ProdutoServico { Nome = "Produto 20", Preco = 20m, NegocioId = 20 });
        db.Transacoes.Add(new Transacao { Descricao = "Venda 20", Valor = 200m, Tipo = "Entrada", NegocioId = 20 });
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new NegociosController(db), usuarioId: 1);
        var result = await controller.LimparDados(10);

        Assert.IsType<OkObjectResult>(result);

        // Unidade 10 deve estar 100% limpa
        Assert.Empty(await db.Clientes.Where(c => c.NegocioId == 10).ToListAsync());
        Assert.Empty(await db.Fornecedores.Where(f => f.NegocioId == 10).ToListAsync());
        Assert.Empty(await db.ProdutosServicos.Where(p => p.NegocioId == 10).ToListAsync());
        Assert.Empty(await db.Transacoes.Where(t => t.NegocioId == 10).ToListAsync());

        // Unidade 20 deve continuar intacta
        Assert.Single(await db.Clientes.Where(c => c.NegocioId == 20).ToListAsync());
        Assert.Single(await db.Fornecedores.Where(f => f.NegocioId == 20).ToListAsync());
        Assert.Single(await db.ProdutosServicos.Where(p => p.NegocioId == 20).ToListAsync());
        Assert.Single(await db.Transacoes.Where(t => t.NegocioId == 20).ToListAsync());
    }

    [Fact]
    public async Task PopularDemonstracao_DeveGerarHistoricoSaudavelENaoDuplicarQuandoReexecutado()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 30, nomeNegocio: "Demo Inicial");

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new NegociosController(db), usuarioId: 1);

        var res1 = Assert.IsType<OkObjectResult>(await controller.PopularDemonstracao(30, "Urban Barber Demo"));
        using var doc1 = TestHelpers.SerializarParaJson(res1.Value);

        Assert.Equal("Urban Barber Demo", doc1.RootElement.GetProperty("nomeNegocio").GetString());
        Assert.Equal(12, doc1.RootElement.GetProperty("produtosCriados").GetInt32());
        Assert.Equal(6, doc1.RootElement.GetProperty("fornecedoresCriados").GetInt32());
        Assert.Equal(15, doc1.RootElement.GetProperty("clientesCriados").GetInt32());

        var entradas = await db.Transacoes.Where(t => t.NegocioId == 30 && t.Tipo == "Entrada").SumAsync(t => t.Valor);
        var saidas = await db.Transacoes.Where(t => t.NegocioId == 30 && t.Tipo == "Saida").SumAsync(t => t.Valor);
        Assert.True(entradas > saidas, "Saldo da demonstração deve ser positivo.");

        // Reexecução não deve duplicar clientes/produtos/fornecedores
        await controller.PopularDemonstracao(30);
        Assert.Equal(12, await db.ProdutosServicos.CountAsync(p => p.NegocioId == 30));
        Assert.Equal(6, await db.Fornecedores.CountAsync(f => f.NegocioId == 30));
        Assert.Equal(15, await db.Clientes.CountAsync(c => c.NegocioId == 30));
    }
}
