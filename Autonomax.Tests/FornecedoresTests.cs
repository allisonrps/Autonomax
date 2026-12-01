using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Autonomax.Backend.Tests;

public class FornecedoresTests
{
    [Fact]
    public async Task CrudFornecedor_DeveCriarBuscarAtualizarEExcluirComSucesso()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new FornecedoresController(db), usuarioId: 1);

        var postResult = await controller.PostFornecedor(new Fornecedor
        {
            Nome = "Distribuidora Papelaria",
            Telefone = "1637221100",
            Categoria = "Insumos",
            Observacoes = "Cartolina e pincéis",
            NegocioId = 1
        });
        var created = Assert.IsType<CreatedAtActionResult>(postResult.Result);
        var fornecedor = Assert.IsType<Fornecedor>(created.Value);

        var getResult = await controller.GetFornecedor(fornecedor.Id);
        var okGet = Assert.IsType<OkObjectResult>(getResult.Result);
        Assert.Equal("Distribuidora Papelaria", Assert.IsType<Fornecedor>(okGet.Value).Nome);

        // Put divergente
        Assert.IsType<BadRequestResult>(await controller.PutFornecedor(fornecedor.Id, new Fornecedor { Id = 999, Nome = "X" }));

        // Put válido
        var putResult = await controller.PutFornecedor(fornecedor.Id, new Fornecedor
        {
            Id = fornecedor.Id,
            Nome = "Distribuidora Papelaria Pro",
            Telefone = "16999991111",
            Categoria = "Matéria-Prima",
            Observacoes = "Entrega em 24h",
            NegocioId = 1
        });
        Assert.IsType<NoContentResult>(putResult);

        var atualizado = await db.Fornecedores.FindAsync(fornecedor.Id);
        Assert.Equal("Distribuidora Papelaria Pro", atualizado!.Nome);

        // Delete
        Assert.IsType<NoContentResult>(await controller.DeleteFornecedor(fornecedor.Id));
        Assert.Null(await db.Fornecedores.FindAsync(fornecedor.Id));
    }

    [Fact]
    public async Task GetFornecedores_DeveSomarSaidasComESemAcentoEIgnorarEntradas()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        var fornecedor = new Fornecedor { Nome = "Gráfica Express", Categoria = "Insumos", NegocioId = 1 };
        db.Fornecedores.Add(fornecedor);
        await db.SaveChangesAsync();

        db.Transacoes.AddRange(
            new Transacao { NegocioId = 1, FornecedorId = fornecedor.Id, Descricao = "Tintas", Valor = 150m, Tipo = "Saida", Data = new DateTime(2026, 4, 5) },
            new Transacao { NegocioId = 1, FornecedorId = fornecedor.Id, Descricao = "Papel", Valor = 250m, Tipo = "Saída", Data = new DateTime(2026, 4, 15) },
            new Transacao { NegocioId = 1, FornecedorId = fornecedor.Id, Descricao = "Reembolso", Valor = 50m, Tipo = "Entrada", Data = new DateTime(2026, 4, 20) }
        );
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new FornecedoresController(db), usuarioId: 1);
        var result = Assert.IsType<OkObjectResult>(await controller.GetFornecedores(1));

        using var doc = TestHelpers.SerializarParaJson(result.Value);
        var lista = doc.RootElement;
        Assert.Equal(1, lista.GetArrayLength());
        Assert.Equal(400m, lista[0].GetProperty("TotalGasto").GetDecimal());
        Assert.Equal(3, lista[0].GetProperty("QtdLancamentos").GetInt32());
        Assert.StartsWith("2026-04-20", lista[0].GetProperty("UltimaMovimentacao").GetString());
    }

    [Fact]
    public async Task GetPorFornecedor_DeveRetornarHistoricoOrdenadoDecrescenteENotFoundParaNegocioErrado()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 2);

        var forn = new Fornecedor { Nome = "Energia CPFL", NegocioId = 1 };
        db.Fornecedores.Add(forn);
        await db.SaveChangesAsync();

        db.Transacoes.AddRange(
            new Transacao { NegocioId = 1, FornecedorId = forn.Id, Descricao = "Fatura Jan", Valor = 210m, Tipo = "Saida", Data = new DateTime(2026, 1, 10) },
            new Transacao { NegocioId = 1, FornecedorId = forn.Id, Descricao = "Fatura Mar", Valor = 260m, Tipo = "Saida", Data = new DateTime(2026, 3, 10) }
        );
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new FornecedoresController(db), usuarioId: 1);

        // Negócio correto
        var ok = Assert.IsType<OkObjectResult>(await controller.GetPorFornecedor(forn.Id, 1));
        using var doc = TestHelpers.SerializarParaJson(ok.Value);
        var transacoes = doc.RootElement.GetProperty("transacoes");
        Assert.Equal(2, transacoes.GetArrayLength());
        Assert.Equal("Fatura Mar", transacoes[0].GetProperty("Descricao").GetString());

        // Outro negócio do mesmo usuário onde o fornecedor não pertence
        var notFound = await controller.GetPorFornecedor(forn.Id, 2);
        Assert.IsType<NotFoundObjectResult>(notFound);
    }
}
