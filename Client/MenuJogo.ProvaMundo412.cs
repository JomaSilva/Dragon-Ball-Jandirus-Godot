#if DEBUG
using Godot;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 412) A bancada percorre os mesmos botoes da partida e espera uma oferta nova vinda do servidor.
	private async void ProvarPainel412(GameClient cli)
	{
		int passou = 0, falhou = 0;
		void Testar(bool ok, string descricao)
		{
			if (ok) { passou++; GD.Print($"[painel412] OK {descricao}"); }
			else { falhou++; GD.PrintErr($"[painel412] FALHA {descricao}"); }
		}
		try
		{
			await ToSignal(GetTree().CreateTimer(2), SceneTreeTimer.SignalName.Timeout);
			await Teclas.ComTeclasDeTesteDoGuia(async () =>
			{
				var v = new Atalho("verbo", "teste417", "Teste");
				Key c = Teclas.Combinar417(new InputEventKey { PhysicalKeycode = Key.Key1, CtrlPressed = true });
				var k = Teclas.Evento417(c);
				bool ligou = Teclas.Ligar(c, v);
				Testar(ligou && c != Key.Key1 && k.CtrlPressed && k.PhysicalKeycode == Key.Key1 && Teclas.Resolver417(k) == c
					&& !Teclas.Bate("aim_head", k) && Teclas.Bate("aim_head", new InputEventKey { PhysicalKeycode = Key.Key1 }), "BAR417.1 Ctrl preserva mira");
				Teclas.Fixar417(1, v);
				Teclas.Fixar417(5, v);
				Testar(Teclas.Barra417(1) == null && Teclas.Barra417(5) == v, "BAR417.2 trocar espaco nao duplica");
				Teclas.Fixar417(0, v);
				Testar(Teclas.Barra417(5) == null && Teclas.AtalhoDe(c) == v, "BAR417.3 soltar da barra mantem a tecla");
				var voz = new Atalho("verbo", "voz417", "Teste de modificador");
				var tecla = new InputEventKey { PhysicalKeycode = Key.V, ShiftPressed = true, Pressed = true };
				Teclas.Ligar(Teclas.Combinar417(tecla), voz);
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.Shift, Pressed = true });
				Teclas.Registrar417(tecla);
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.Shift, Pressed = false });
				bool semVoz = !Teclas.Disponivel417("falar_voz");
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.V, Pressed = false });
				semVoz &= !Teclas.Disponivel417("falar_voz", pulso: true);
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.V, Pressed = true });
				bool simples = Teclas.Disponivel417("falar_voz");
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.V, Pressed = false });
				Teclas.Registrar417(tecla);
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.V, Pressed = false, ShiftPressed = true });
				Teclas.Registrar417(new InputEventKey { PhysicalKeycode = Key.Shift, Pressed = false });
				Testar(semVoz && simples && !Teclas.Disponivel417("falar_voz", pulso: true), "BAR417.4 soltar modificador nao abre o microfone");
				Teclas.SoltarTudo417();
				var perdida = new Atalho("forma", "outra417", "Forma ausente");
				Teclas.Fixar417(7, perdida);
				bool apareceu = Teclas.Vinculos417().Count(p => p.Key == Key.None && p.Value == perdida) == 1;
				Teclas.Fixar417(0, perdida);
				Testar(apareceu && !Teclas.Vinculos417().Any(p => p.Value == perdida), "BAR417.5 remover forma da barra mesmo sem tecla");
				await System.Threading.Tasks.Task.CompletedTask;
			});
			Abrir();
			IrPara("World");
			Button? Achar(Node raiz, string texto)
			{
				if (raiz is Button b && b.Text == Idioma.T(texto) && b.IsVisibleInTree()) return b;
				foreach (var n in raiz.GetChildren()) if (Achar(n, texto) is { } botao) return botao;
				return null;
			}
			async System.Threading.Tasks.Task Pausa() => await ToSignal(GetTree().CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
			var palco = Jandirus.Server.GameServer.Instance ?? throw new InvalidOperationException("Host ausente.");
			async System.Threading.Tasks.Task Fotografar(string grupo, Func<System.Threading.Tasks.Task> etapa)
			{
				try { await etapa(); }
				catch (Exception ex) { Testar(false, "fotos de " + grupo + "   " + ex); Fechar(); }
			}
			async System.Threading.Tasks.Task Foto(string nome)
			{
				await Pausa();
				string arq = "user://painel417-" + nome + ".png";
				Testar(GetViewport().GetTexture().GetImage().SavePng(arq) == Error.Ok, "foto " + nome);
			}
			async System.Threading.Tasks.Task Paginas(string aba)
			{
				if (cli.Ofertas412 is not { } q || q.Aba != aba) return;
				int paginas = Math.Max(1, (q.Linhas.Count + PorPagina412 - 1) / PorPagina412);
				for (int i = 0; i < paginas; i++)
				{
					_pagina412 = i;
					Reabrir412();
					await Pausa();
					_rolagemDaPagina.ScrollVertical = 298;
					await Foto($"{aba}-{i+1}");
					if (_rolagemDaPagina.GetVScrollBar().MaxValue - _rolagemDaPagina.Size.Y > _rolagemDaPagina.ScrollVertical + 20)
					{
						_rolagemDaPagina.ScrollVertical = 4000;
						await Foto($"{aba}-{i+1}-fim");
					}
				}
				_rolagemDaPagina.ScrollVertical = 0;
				_pagina412 = 0;
			}
			async System.Threading.Tasks.Task Visitar(string nome, string aba)
			{
				await Pausa();
				int? antes = cli.Ofertas412?.Nonce;
				var b = Achar(_painel, nome);
				b?.EmitSignal(BaseButton.SignalName.Pressed);
				for (int i = 0; i < 12; i++)
				{
					await Pausa();
					if (cli.Ofertas412?.Nonce != antes) break;
				}
				Testar(b != null && cli.Ofertas412 is { } q && q.Nonce != antes && q.Aba == aba && q.Linhas.Count > 0
					&& q.Zona == cli.Zone.Hash && _aba == "World", "painel ativo " + aba);
			}
			// (2026-12-17, o pedido 426) Entrar pelos botoes de verdade. O teste mantem a compra habilitada para provar a recusa.
			async System.Threading.Tasks.Task Cidade426()
			{
				string idioma = Idioma.Atual;
				Action? voltar = null;
				try
				{
					await Foto("426-inicio");
					await Visitar("Cidade e lojas", "cidade");
					var q = cli.Ofertas412!;
					var p = q.Locais.Last().Lugar;
					var alvo = new Vector2(p.X, p.Y);
					var navegar = _conteudo.FindChild("Distancia426", true, false) as Label;
					Testar(navegar != null && navegar.IsVisibleInTree() && navegar.Text.Contains("blocos"), "Z426.12. painel mostra o rumo e a distancia");
					await Foto("426-praca");
					Idioma.Aplicar(Idioma.Ingles);
					Reabrir412();
					await Foto("426-square");
					Idioma.Aplicar(idioma);
					Reabrir412();
					await Pausa();
					Achar(_painel, "Marcar praça")?.EmitSignal(BaseButton.SignalName.Pressed);
					await Pausa();
					Testar(cli.Marca426 == alvo && Achar(_painel, "Desmarcar praça") != null, "Z426.13. rumo selecionado");
					Achar(_painel, "Voltar ao planeta")?.EmitSignal(BaseButton.SignalName.Pressed);
					await Pausa();
					var mapa = _conteudo.FindChild("MapaDoLugar", true, false) as MapaDoLugarNaTela;
					for (int i = 0; i < 12 && mapa?.PracaNoMapa426 == null; i++) await Pausa();
					if (mapa != null) _rolagemDaPagina.EnsureControlVisible(mapa);
					await Foto("426-mapa");
					Testar(mapa?.PracaNoMapa426 != null, "Z426.14. praca no mapa");
					Fechar();
					await Foto("426-guia");
					Testar(Hud.Instancia?.RotaNaTela426 != null && Hud.Instancia.RumoDaRota426.Length() > .99f, "Z426.15. agulha na tela");
					Abrir();
					IrPara("World");
					_aberto412 = true;
					Reabrir412();
					await Pausa();
					voltar = palco.VisitarPraca426(cli.LocalId, alvo);
					await Pausa();
					await Pausa();
					await Visitar("Cidade e lojas", "cidade");
					await Foto("426-servicos");
					await Visitar("Imóveis e lojas de jogadores", "cidade");
					await Foto("426-lojas");
					const string comprar = "Comprar sala comercial · 12.000 Zeni";
					await Visitar(comprar, "cidade");
					await Foto("426-sem-zeni");
					var aviso = _conteudo.FindChild("Aviso426", true, false) as Label;
					Testar(cli.Ofertas412?.Zeni426 == 0 && aviso != null && aviso.IsVisibleInTree() && aviso.Text.Contains("Faltam 12.000")
						&& Achar(_painel, comprar) != null, "Z426.16. falta de Zeni visivel e oferta mantida");
					Idioma.Aplicar(Idioma.Ingles);
					Reabrir412();
					await Foto("426-no-zeni");
					aviso = _conteudo.FindChild("Aviso426", true, false) as Label;
					Testar(aviso != null && aviso.Text.Contains("Not enough Zeni") && aviso.Text.Contains("Short by 12,000"), "Z426.17. aviso em ingles");
					palco.CreditoDeTeste426(cli.LocalId);
					for (int i = 0; i < 12 && cli.Zeni != 12000; i++) await Pausa();
					await Pausa();
					Testar(cli.Zeni == 12000 && aviso != null && !aviso.IsVisibleInTree(), "Z426.19. credito externo retira o aviso antigo");
					await Foto("426-funded");
					Idioma.Aplicar(idioma);
					Reabrir412();
					await Pausa();
					Achar(_painel, "Desmarcar praça")?.EmitSignal(BaseButton.SignalName.Pressed);
					await Pausa();
					Testar(cli.Marca426 == null && Hud.Instancia?.RotaNaTela426 == null, "Z426.18. retirada da rota");
				}
				finally
				{
					cli.Marcar426(null);
					Idioma.Aplicar(idioma);
					voltar?.Invoke();
					_aberto412 = true;
					Reabrir412();
					await Pausa();
				}
			}
			await Visitar("Universo vivo   ·   Cidades, missões e torneios", "crise");
			if (_aberto412)
			{
				await Cidade426();
				foreach (var lugar in Lugares412.Skip(1))
				{
					if (lugar.Aba == "mesa") palco.MostruarioCampo417(cli.LocalId, "mesa");
					await Visitar(lugar.Nome, lugar.Aba);
					if (lugar.Aba == "cidade") await Foto("indice");
					await Paginas(lugar.Aba);
					if (lugar.Aba == "cidade")
					{
						await Pausa();
						GetViewport().GetTexture().GetImage().SavePng("user://painel412.png");
						GD.Print("[painel412] imagem " + ProjectSettings.GlobalizePath("user://painel412.png"));
					}
				}
				Achar(_painel, "Voltar ao planeta")?.EmitSignal(BaseButton.SignalName.Pressed);
				await Pausa();
				Testar(!_aberto412 && _aba == "World", "voltar ao planeta");
			}
			Fechar();
			await Pausa();
			await Fotografar("teclas", () => FotosTeclas417(cli, Foto));
			await Fotografar("viagem", () => FotosViagem417(cli, Foto));
			await Fotografar("treino", () => FotosTreino417(cli, Foto));
			if (Chat.Instancia is { } conversa) conversa.Visible = false;
			await Fotografar("capital", () => FotosCapital417(cli, Foto));
			await Fotografar("alem", () => FotosAlem417(cli, Foto));
			await Fotografar("cidade", () => FotosCidade417(cli, Foto));
			palco.MostruarioCampo417(cli.LocalId, "foto417");
			for (int i = 0; i < 24; i++)
			{
				await Pausa();
				if (cli.Aparencia412?.Pontos.Count(a => a.Tipo is >= 50 and <= 54) >= 5) break;
			}
			await Pausa();
			Testar(cli.Aparencia412?.Pontos.Count(a => a.Tipo is >= 50 and <= 54) >= 5, "palco de exploracao");
			await Foto("campo-npcs");
			palco.MostruarioCampo417(cli.LocalId, "oficina");
			for (int i = 0; i < 16 && cli.Aparencia412?.Pontos.Any(a => a.Tipo == 56) != true; i++) await Pausa();
			await Foto("base-comodos");
			this.Abrir();
			IrPara("World");
			_aberto412 = true;
			cli.SendVerbo("mundo412", "oficina");
			for (int i = 0; i < 12 && cli.Ofertas412?.Aba != "oficina"; i++) await Pausa();
			Testar(cli.Ofertas412?.Linhas.Any(l => l.Rotulo == "Recolher a produção") == true, "oferta de fazenda instalada");
			await Pausa();
			_rolagemDaPagina.ScrollVertical = 298;
			await Foto("base-fazenda");
			_aberto412 = false;
			Fechar();
			foreach (int lado in new[] { 0, 2 })
			{
				palco.VisitarCasa417(cli.LocalId, lado);
				await Pausa();
				await Pausa();
				string nome = lado == 0 ? "cozinha" : "gravidade";
				await Foto("base-" + nome);
				this.Abrir();
				IrPara("World");
				_aberto412 = true;
				cli.Ofertas412 = null;
				cli.SendVerbo("mundo412", "oficina");
				for (int i = 0; i < 12 && cli.Ofertas412?.Aba != "oficina"; i++) await Pausa();
				Testar(cli.Ofertas412?.Linhas.Any(l => l.Rotulo == (lado == 0 ? "Cozinha" : "Câmara de gravidade")) == true, "sala " + nome);
				await Pausa();
				_rolagemDaPagina.ScrollVertical = 298;
				await Foto("base-opcoes-" + nome);
				if (lado == 2) await FotosDosRobos420(cli, Testar);
				_aberto412 = false;
				Fechar();
			}
			if (Chat.Instancia is { } volta) volta.Visible = true;
		}
		catch (Exception ex) { Testar(false, "execucao   " + ex); }
		GD.Print($"[painel412] ================ {passou} OK, {falhou} FALHA(S) ================");
	}
}
#endif
