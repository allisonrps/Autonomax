using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Autonomax.Backend.Tests;

public class ClientesTests
{
    [Fact]
    public async Task CrudCliente_DeveCriarBuscarAtualizarEExcluirComSucesso()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ClientesController(db), usuarioId: 1);

        // Criar
        var postResult = await controller.PostCliente(new Cliente
        {
            Nome = "Açougue Central",
            Celular = "16999990000",
            Cidade = "Franca",
            Estado = "SP",
            Tags = "VIP, Cartazes",
            NegocioId = 1
        });
        var created = Assert.IsType<CreatedAtActionResult>(postResult.Result);
        var cliente = Assert.IsType<Cliente>(created.Value);
        Assert.True(cliente.Id > 0);

        // Buscar por ID
        var getResult = await controller.GetById(cliente.Id);
        var encontrado = Assert.IsType<Cliente>(getResult.Value);
        Assert.Equal("Açougue Central", encontrado.Nome);

        // Atualizar com ID divergente -> BadRequest
        var badPut = await controller.PutCliente(cliente.Id, new Cliente { Id = cliente.Id + 99, Nome = "Errado" });
        Assert.IsType<BadRequestResult>(badPut);

        // Atualizar válido
        var putOk = await controller.PutCliente(cliente.Id, new Cliente
        {
            Id = cliente.Id,
            Nome = "Açougue Central Premium",
            Celular = "16988887777",
            Cidade = "Franca",
            Estado = "SP",
            Tags = "VIP, Recorrente",
            Observacoes = "Compra semanal",
            NegocioId = 1
        });
        Assert.IsType<NoContentResult>(putOk);

        var aposUpdate = await db.Clientes.FindAsync(cliente.Id);
        Assert.Equal("Açougue Central Premium", aposUpdate!.Nome);
        Assert.Equal("16988887777", aposUpdate.Celular);

        // Excluir
        var delResult = await controller.DeleteCliente(cliente.Id);
        Assert.IsType<NoContentResult>(delResult);
        Assert.Null(await db.Clientes.FindAsync(cliente.Id));
    }

    [Fact]
    public async Task GetClientes_DeveCalcularTotalCompradoSomenteDeEntradasEOrdenarPorNome()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        var clienteB = new Cliente { Nome = "Mercado Z", NegocioId = 1 };
        var clienteA = new Cliente { Nome = "Açougue A", NegocioId = 1 };
        db.Clientes.AddRange(clienteB, clienteA);
        await db.SaveChangesAsync();

        db.Transacoes.AddRange(
            new Transacao { NegocioId = 1, ClienteId = clienteA.Id, Descricao = "Venda 1", Valor = 120m, Tipo = "Entrada", Data = new DateTime(2026, 5, 10) },
            new Transacao { NegocioId = 1, ClienteId = clienteA.Id, Descricao = "Venda 2", Valor = 80m, Tipo = "Entrada", Data = new DateTime(2026, 5, 20) },
            new Transacao { NegocioId = 1, ClienteId = clienteA.Id, Descricao = "Estorno/Saida", Valor = 50m, Tipo = "Saida", Data = new DateTime(2026, 5, 21) }
        );
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ClientesController(db), usuarioId: 1);
        var result = Assert.IsType<OkObjectResult>(await controller.GetClientes(1));

        using var doc = TestHelpers.SerializarParaJson(result.Value);
        var lista = doc.RootElement;
        Assert.Equal(2, lista.GetArrayLength());

        // Ordenado alfabeticamente: Açougue A primeiro, Mercado Z depois
        Assert.Equal("Açougue A", lista[0].GetProperty("Nome").GetString());
        Assert.Equal(200m, lista[0].GetProperty("TotalComprado").GetDecimal());
        Assert.Equal(3, lista[0].GetProperty("QtdMovimentacoes").GetInt32());
        Assert.StartsWith("2026-05-21", lista[0].GetProperty("UltimaMovimentacao").GetString());

        Assert.Equal("Mercado Z", lista[1].GetProperty("Nome").GetString());
        Assert.Equal(0m, lista[1].GetProperty("TotalComprado").GetDecimal());
    }

    [Fact]
    public async Task GetRanking_DeveRetornarTop10OrdenadoPorTotalGastoIgnorandoSaidasEVendasAvulsas()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        var clientes = new List<Cliente>();
        for (int i = 1; i <= 12; i++)
        {
            clientes.Add(new Cliente { Nome = $"Cliente {i:D2}", NegocioId = 1 });
        }
        db.Clientes.AddRange(clientes);
        await db.SaveChangesAsync();

        // Cada cliente gasta i * 100 em Entrada
        for (int i = 0; i < clientes.Count; i++)
        {
            db.Transacoes.Add(new Transacao
            {
                NegocioId = 1,
                ClienteId = clientes[i].Id,
                Descricao = "Pedido",
                Valor = (i + 1) * 100m,
                Tipo = "Entrada"
            });
        }

        // Venda avulsa (ClienteId null) e saída grande não devem entrar no ranking
        db.Transacoes.Add(new Transacao { NegocioId = 1, ClienteId = null, Descricao = "Avulsa", Valor = 99999m, Tipo = "Entrada" });
        db.Transacoes.Add(new Transacao { NegocioId = 1, ClienteId = clientes[0].Id, Descricao = "Saida", Valor = 50000m, Tipo = "Saida" });
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ClientesController(db), usuarioId: 1);
        var result = Assert.IsType<OkObjectResult>(await controller.GetRanking(1));

        using var doc = TestHelpers.SerializarParaJson(result.Value);
        var ranking = doc.RootElement;

        Assert.Equal(10, ranking.GetArrayLength());
        Assert.Equal("Cliente 12", ranking[0].GetProperty("NomeCliente").GetString());
        Assert.Equal(1200m, ranking[0].GetProperty("TotalGasto").GetDecimal());
        Assert.Equal("Cliente 03", ranking[9].GetProperty("NomeCliente").GetString());
        Assert.Equal(300m, ranking[9].GetProperty("TotalGasto").GetDecimal());
    }
}
