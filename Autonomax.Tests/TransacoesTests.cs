using System.Text;
using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Xunit;

namespace Autonomax.Backend.Tests;

public class TransacoesTests
{
    static TransacoesTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    [Fact]
    public async Task PostTransacao_DeveAplicarDefaultsExtrairItensDaDescricaoESincronizarCatalogoApenasEmEntradas()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new TransacoesController(db), usuarioId: 1);

        // 1. Entrada sem Status/MetodoPagamento/Itens explicitos
        var postEntrada = await controller.PostTransacao(new Transacao
        {
            NegocioId = 1,
            Descricao = "3x Cartaz Promocional, 2x Faixa Lona",
            Valor = 180m,
            Desconto = 20m,
            Tipo = "Entrada",
            Status = "",
            MetodoPagamento = ""
        });

        var okEntrada = Assert.IsType<OkObjectResult>(postEntrada.Result);
        var entradaCriada = Assert.IsType<Transacao>(okEntrada.Value);

        Assert.Equal("Pendente", entradaCriada.Status);
        Assert.Equal("Pix", entradaCriada.MetodoPagamento);
        Assert.NotEqual(DateTime.MinValue, entradaCriada.Data);
        Assert.Equal(2, entradaCriada.Itens.Count);
        Assert.Contains(entradaCriada.Itens, i => i.Nome == "Cartaz Promocional" && i.Quantidade == 3);
        Assert.Contains(entradaCriada.Itens, i => i.Nome == "Faixa Lona" && i.Quantidade == 2);

        // Catálogo deve ter sido sincronizado com os itens da venda
        var catalogo = await db.ProdutosServicos.Where(p => p.NegocioId == 1).ToListAsync();
        Assert.Contains(catalogo, p => p.Nome.Equals("Cartaz Promocional", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(catalogo, p => p.Nome.Equals("Faixa Lona", StringComparison.OrdinalIgnoreCase));

        // 2. Saída (despesa) NÃO deve poluir o catálogo
        var postSaida = await controller.PostTransacao(new Transacao
        {
            NegocioId = 1,
            Descricao = "Compra de Tinta Preta",
            Valor = 95m,
            Tipo = "Saida",
            Status = "Pago",
            MetodoPagamento = "Cartão de Débito"
        });
        Assert.IsType<OkObjectResult>(postSaida.Result);

        var catalogoAposSaida = await db.ProdutosServicos.Where(p => p.NegocioId == 1).ToListAsync();
        Assert.DoesNotContain(catalogoAposSaida, p => p.Nome.Equals("Compra de Tinta Preta", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PutEDeleteTransacao_DeveAtualizarCamposSubstituirItensEExcluirCorretamente()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new TransacoesController(db), usuarioId: 1);

        var post = await controller.PostTransacao(new Transacao
        {
            NegocioId = 1,
            Descricao = "1x Cartaz P",
            Valor = 30m,
            Tipo = "Entrada",
            Status = "Pendente",
            Data = new DateTime(2026, 8, 10)
        });
        var criada = Assert.IsType<Transacao>(Assert.IsType<OkObjectResult>(post.Result).Value);

        // ID divergente -> BadRequest
        Assert.IsType<BadRequestResult>(await controller.PutTransacao(criada.Id, new Transacao { Id = 9999, NegocioId = 1 }));

        // ID inexistente -> NotFound
        Assert.IsType<NotFoundResult>(await controller.PutTransacao(9999, new Transacao { Id = 9999, NegocioId = 1 }));

        // Put válido alterando valor, desconto, status e itens
        var putOk = await controller.PutTransacao(criada.Id, new Transacao
        {
            Id = criada.Id,
            NegocioId = 1,
            Descricao = "5x Cartaz G",
            Valor = 150m,
            Desconto = 15m,
            Tipo = "Entrada",
            Status = "Pago",
            MetodoPagamento = "Cartão de Crédito",
            Data = new DateTime(2026, 8, 12),
            Itens = new List<ItemTransacao>
            {
                new() { Nome = "5x Cartaz G", Quantidade = 1 }
            }
        });
        Assert.IsType<NoContentResult>(putOk);

        var atualizada = await db.Transacoes.Include(t => t.Itens).FirstAsync(t => t.Id == criada.Id);
        Assert.Equal(150m, atualizada.Valor);
        Assert.Equal(15m, atualizada.Desconto);
        Assert.Equal("Pago", atualizada.Status);
        Assert.Single(atualizada.Itens);
        Assert.Equal("Cartaz G", atualizada.Itens[0].Nome);
        Assert.Equal(5, atualizada.Itens[0].Quantidade);

        // Delete
        Assert.IsType<NoContentResult>(await controller.DeleteTransacao(criada.Id));
        Assert.Null(await db.Transacoes.FindAsync(criada.Id));
    }

    [Fact]
    public async Task FiltrosDeTransacoes_PorPeriodoPorClienteEPorFornecedorDevemRetornarDadosExatos()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        var cliente = new Cliente { Nome = "Supermercado Boa Compra", NegocioId = 1 };
        var fornecedor = new Fornecedor { Nome = "Atacadão das Tintas", NegocioId = 1 };
        db.Clientes.Add(cliente);
        db.Fornecedores.Add(fornecedor);
        await db.SaveChangesAsync();

        db.Transacoes.AddRange(
            new Transacao { NegocioId = 1, ClienteId = cliente.Id, Descricao = "Venda Outubro", Valor = 200m, Tipo = "Entrada", Data = new DateTime(2026, 10, 5) },
            new Transacao { NegocioId = 1, ClienteId = cliente.Id, Descricao = "Venda Novembro", Valor = 350m, Tipo = "Entrada", Data = new DateTime(2026, 11, 10) },
            new Transacao { NegocioId = 1, FornecedorId = fornecedor.Id, Descricao = "Compra Tinta Novembro", Valor = 120m, Tipo = "Saida", Data = new DateTime(2026, 11, 12) }
        );
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new TransacoesController(db), usuarioId: 1);

        // Período 11/2026 -> deve retornar 2 transações
        var periodoRes = await controller.GetTransacoesPorPeriodo(1, 11, 2026);
        var periodoLista = Assert.IsAssignableFrom<IEnumerable<Transacao>>(periodoRes.Value).ToList();
        Assert.Equal(2, periodoLista.Count);
        Assert.All(periodoLista, t => Assert.Equal(11, t.Data.Month));

        // Por Cliente -> deve retornar 2 vendas ordenadas por data decrescente
        var clienteRes = Assert.IsType<OkObjectResult>(await controller.GetPorCliente(cliente.Id, 1));
        using var docCli = TestHelpers.SerializarParaJson(clienteRes.Value);
        var txCli = docCli.RootElement.GetProperty("transacoes");
        Assert.Equal(2, txCli.GetArrayLength());
        Assert.Equal("Venda Novembro", txCli[0].GetProperty("Descricao").GetString());

        // Por Fornecedor -> deve retornar 1 despesa
        var fornRes = Assert.IsType<OkObjectResult>(await controller.GetPorFornecedor(fornecedor.Id, 1));
        using var docForn = TestHelpers.SerializarParaJson(fornRes.Value);
        var txForn = docForn.RootElement.GetProperty("transacoes");
        Assert.Equal(1, txForn.GetArrayLength());
        Assert.Equal("Compra Tinta Novembro", txForn[0].GetProperty("Descricao").GetString());

        // Cliente inexistente -> NotFound
        Assert.IsType<NotFoundObjectResult>(await controller.GetPorCliente(9999, 1));
    }

    [Fact]
    public async Task RelatoriosPdf_DevemGerarArquivosPdfValidosParaClienteFornecedorEFluxoCaixa()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        var cliente = new Cliente { Nome = "Casa de Carnes Premium", Celular = "16999998888", NegocioId = 1 };
        var fornecedor = new Fornecedor { Nome = "Papelaria Central", Telefone = "1637001122", Categoria = "Insumos", NegocioId = 1 };
        db.Clientes.Add(cliente);
        db.Fornecedores.Add(fornecedor);
        await db.SaveChangesAsync();

        db.Transacoes.AddRange(
            new Transacao
            {
                NegocioId = 1,
                ClienteId = cliente.Id,
                Descricao = "4x Cartaz G",
                Valor = 120m,
                Tipo = "Entrada",
                Status = "Pago",
                MetodoPagamento = "Pix",
                Data = new DateTime(2026, 11, 5)
            },
            new Transacao
            {
                NegocioId = 1,
                FornecedorId = fornecedor.Id,
                Descricao = "Resma Papel A3",
                Valor = 65m,
                Tipo = "Saida",
                Status = "Pago",
                MetodoPagamento = "Pix",
                Data = new DateTime(2026, 11, 6)
            }
        );
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new TransacoesController(db), usuarioId: 1);

        // PDF Cliente
        var pdfCliente = Assert.IsType<FileContentResult>(await controller.GerarRelatorioCliente(cliente.Id));
        Assert.Equal("application/pdf", pdfCliente.ContentType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfCliente.FileContents, 0, 5));

        // PDF Fornecedor
        var pdfFornecedor = Assert.IsType<FileContentResult>(await controller.GerarRelatorioFornecedor(fornecedor.Id));
        Assert.Equal("application/pdf", pdfFornecedor.ContentType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfFornecedor.FileContents, 0, 5));

        // PDF Fluxo de Caixa
        var pdfFluxo = Assert.IsType<FileContentResult>(await controller.GerarRelatorioFluxoCaixa(1, 11, 2026));
        Assert.Equal("application/pdf", pdfFluxo.ContentType);
        Assert.Equal("FluxoCaixa_11_2026.pdf", pdfFluxo.FileDownloadName);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfFluxo.FileContents, 0, 5));

        // PDF inexistente -> NotFound
        Assert.IsType<NotFoundObjectResult>(await controller.GerarRelatorioCliente(9999));
        Assert.IsType<NotFoundObjectResult>(await controller.GerarRelatorioFornecedor(9999));
    }
}
