using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Autonomax.Backend.Tests;

public class DashboardTests
{
    [Fact]
    public async Task GetDashboard_DeveConsolidarResumoGeralRankingTop5EHistoricoMensalIsoladoPorNegocio()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 2);

        // 6 clientes no Negócio 1
        var clientes = Enumerable.Range(1, 6)
            .Select(i => new Cliente { Nome = $"Cliente {i}", NegocioId = 1 })
            .ToList();
        db.Clientes.AddRange(clientes);
        await db.SaveChangesAsync();

        // Entradas para os 6 clientes em meses diferentes
        for (int i = 0; i < 6; i++)
        {
            db.Transacoes.Add(new Transacao
            {
                NegocioId = 1,
                ClienteId = clientes[i].Id,
                Descricao = $"Servico {i + 1}",
                Valor = (i + 1) * 100m, // 100, 200, 300, 400, 500, 600 -> total 2100
                Tipo = "Entrada",
                Data = new DateTime(2026, i + 1, 15)
            });
        }

        // Segunda compra para o Cliente 6 (passa para 900 total, 2 serviços)
        db.Transacoes.Add(new Transacao
        {
            NegocioId = 1,
            ClienteId = clientes[5].Id,
            Descricao = "Servico Extra",
            Valor = 300m,
            Tipo = "Entrada",
            Data = new DateTime(2026, 6, 20)
        });

        // Saída no Negócio 1
        db.Transacoes.Add(new Transacao
        {
            NegocioId = 1,
            Descricao = "Aluguel",
            Valor = 800m,
            Tipo = "Saida",
            Data = new DateTime(2026, 6, 5)
        });

        // Transação em outro negócio (NÃO pode contaminar Negócio 1)
        db.Transacoes.Add(new Transacao
        {
            NegocioId = 2,
            Descricao = "Venda Outro Negocio",
            Valor = 9999m,
            Tipo = "Entrada",
            Data = new DateTime(2026, 6, 10)
        });

        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new DashboardController(db), usuarioId: 1);
        var result = Assert.IsType<OkObjectResult>(await controller.GetDashboard(1));

        using var doc = TestHelpers.SerializarParaJson(result.Value);
        var root = doc.RootElement;

        // ResumoGeral: Entradas = 2400, Saidas = 800, Saldo = 1600
        var resumo = root.GetProperty("ResumoGeral");
        Assert.Equal(2400m, resumo.GetProperty("Entradas").GetDecimal());
        Assert.Equal(800m, resumo.GetProperty("Saidas").GetDecimal());
        Assert.Equal(1600m, resumo.GetProperty("Saldo").GetDecimal());

        // Ranking Top 5
        var ranking = root.GetProperty("Ranking");
        Assert.Equal(5, ranking.GetArrayLength());
        Assert.Equal("Cliente 6", ranking[0].GetProperty("NomeCliente").GetString());
        Assert.Equal(900m, ranking[0].GetProperty("TotalInvestido").GetDecimal());
        Assert.Equal(2, ranking[0].GetProperty("QuantidadeServicos").GetInt32());
        Assert.Equal("Cliente 2", ranking[4].GetProperty("NomeCliente").GetString());

        // HistoricoMensal
        var historico = root.GetProperty("HistoricoMensal");
        Assert.Equal(6, historico.GetArrayLength());
        var mesJunho = historico.EnumerateArray().First(m => m.GetProperty("MesAno").GetString() == "06/2026");
        Assert.Equal(900m, mesJunho.GetProperty("Entradas").GetDecimal());
        Assert.Equal(800m, mesJunho.GetProperty("Saidas").GetDecimal());
    }

    [Fact]
    public async Task GetDashboard_DeveCalcularSaldoNegativoERetornarZerosQuandoNegocioVazio()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 10);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 11);

        db.Transacoes.Add(new Transacao { NegocioId = 10, Descricao = "Despesa Alta", Valor = 1200m, Tipo = "Saida", Data = new DateTime(2026, 5, 1) });
        db.Transacoes.Add(new Transacao { NegocioId = 10, Descricao = "Venda Pequena", Valor = 200m, Tipo = "Entrada", Data = new DateTime(2026, 5, 2) });
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new DashboardController(db), usuarioId: 1);

        // Saldo negativo
        var resNegativo = Assert.IsType<OkObjectResult>(await controller.GetDashboard(10));
        using var docNeg = TestHelpers.SerializarParaJson(resNegativo.Value);
        Assert.Equal(-1000m, docNeg.RootElement.GetProperty("ResumoGeral").GetProperty("Saldo").GetDecimal());

        // Negócio vazio
        var resVazio = Assert.IsType<OkObjectResult>(await controller.GetDashboard(11));
        using var docVazio = TestHelpers.SerializarParaJson(resVazio.Value);
        Assert.Equal(0m, docVazio.RootElement.GetProperty("ResumoGeral").GetProperty("Entradas").GetDecimal());
        Assert.Equal(0m, docVazio.RootElement.GetProperty("ResumoGeral").GetProperty("Saldo").GetDecimal());
        Assert.Equal(0, docVazio.RootElement.GetProperty("Ranking").GetArrayLength());
    }
}
