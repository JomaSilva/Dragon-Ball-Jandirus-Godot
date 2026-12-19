#if DEBUG
using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-17, o pedido 420) A oferta vem da sala real e cada resposta passa pelo cliente e pelo servidor.
	private async Task FotosDosRobos420(GameClient cli, Action<bool,string> testar)
	{
		const string treinar = "Treinar com três robôs por até 5 minutos";
		var mundo = World.Instancia ?? throw new InvalidOperationException("Sem mapa");
		var cena = mundo.GetNode<CenaViva412>("Universo412");
		var tela = TelaDoTreinoFocado.Instancia ?? throw new InvalidOperationException("Sem tela");
		var q = cli.Ofertas412!;
		int ajustar = q.Linhas.FindIndex(l => l.Botao && l.Rotulo == "Ajustar gravidade · 0 desliga");
		if (ajustar < 0) throw new InvalidOperationException("Sem ajuste de gravidade");
		cli.SendVerbo("mundo412", $"{q.Nonce}|{ajustar}|80");
		for (int i = 0; i < 35 && cli.Ofertas412 == q; i++)
			await ToSignal(GetTree().CreateTimer(.05), SceneTreeTimer.SignalName.Timeout);
		var espera = cli.Ofertas412!;
		bool pendente = espera != q && espera.Linhas.Any(l => l.Rotulo.StartsWith("Mudando para 80x", StringComparison.Ordinal));
		for (int i = 0; i < 80 && cli.Ofertas412 == espera; i++)
			await ToSignal(GetTree().CreateTimer(.1), SceneTreeTimer.SignalName.Timeout);
		q = cli.Ofertas412!;
		testar(pendente && q != espera && q.Linhas.Any(l => l.Rotulo == treinar), "SALA420.6 ajuste atualiza o painel sozinho");
		if (q == espera)
		{
			// (2026-12-17, o pedido 420) Se a prova da espera falhou, ainda testar as outras etapas pelo Atualizar.
			cli.SendVerbo("mundo412", "oficina");
			await ToSignal(GetTree().CreateTimer(.5), SceneTreeTimer.SignalName.Timeout);
			q = cli.Ofertas412!;
		}
		int indice = q.Linhas.FindIndex(l => l.Botao && l.Rotulo == treinar);
		testar(indice >= 0, "SALA420.1 oferta de treino na maquina ligada");
		if (indice < 0) return;
		_pagina412 = indice / PorPagina412;
		Reabrir412();
		await ToSignal(GetTree().CreateTimer(.22), SceneTreeTimer.SignalName.Timeout);
		_rolagemDaPagina.ScrollVertical = 4000;
		await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
		using (var img = GetViewport().GetTexture().GetImage())
			testar(img.SavePng("user://painel417-sala420-menu.png") == Error.Ok, "foto do painel de gravidade");
		Button? Encontrar(Node n)
		{
			if (n is Button b && b.Text == Idioma.T(treinar) && b.IsVisibleInTree()) return b;
			foreach (var filho in n.GetChildren()) if (Encontrar(filho) is { } botao) return botao;
			return null;
		}
		var inicio = Encontrar(_painel) ?? throw new InvalidOperationException("Sem botao dos robos");
		inicio.EmitSignal(BaseButton.SignalName.Pressed);
		for (int i = 0; i < 40 && !cli.NosRobos420; i++)
			await ToSignal(GetTree().CreateTimer(.05), SceneTreeTimer.SignalName.Timeout);
		testar(cli.NosRobos420 && !Aberto && cli.Campo420 == 80 && cli.FocoPrazoMs is > 0 and <= 900, "SALA420.2 entrada pela oficina");
		if (!cli.NosRobos420) return;
		bool viu = false, passo = false, errou = false, letras = true;
		int respondeu = 0, certas = 0, quadros = 0, ultima = 0, visto = 0, melhor = 1000;
		ulong start = Time.GetTicksMsec(), gravado = 0;
		var inicioPos = mundo.PosicaoLocal;
		void Apertar(char c)
		{
			using var tecla = new InputEventKey { Pressed = true, PhysicalKeycode = (Key)c };
			tela._UnhandledInput(tecla);
		}
		try
		{
			while (cli.NosRobos420 && Time.GetTicksMsec() - start < 7300)
			{
				await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
				if (!cli.NosRobos420) break;
				ulong tempo = Time.GetTicksMsec() - start;
				int rodada = cli.Rodada420, ms = cli.Decorrido420;
				if (visto != rodada)
				{
					visto = rodada;
					if (cli.FocoVeredito == 1) certas++;
					if (cli.FocoVeredito == 2 && cli.FocoBonus < 1.6) errou = true;
					letras &= "WASD".Contains(cli.FocoLetra);
				}
				viu |= cena.MostrouRobos420;
				passo |= cena.Desvio420.Length() > 9 && cli.FocoVeredito == 1;
				if (tempo >= gravado)
				{
					gravado = tempo + 15;
					using var img = GetViewport().GetTexture().GetImage();
					if (img.SaveJpg($"user://robo420-{tempo:D6}.jpg", .98f) == Error.Ok) quadros++;
					if (cli.FocoVeredito == 1 && Math.Abs(ms - 111) < melhor && cena.Desvio420.Length() > 10)
					{
						melhor = Math.Abs(ms - 111);
						img.SavePng("user://painel417-sala420-tiro.png");
					}
					if (!cli.EmDisparo420 && respondeu == 0 && ms > 180) img.SavePng("user://painel417-sala420-mira.png");
				}
				if (ultima == rodada || ms < cli.Intervalo420 + 470) continue;
				ultima = rodada;
				Apertar('X');
				char letra = cli.FocoLetra;
				Apertar(respondeu == 4 ? letra == 'A' ? 'D' : 'A' : letra);
				Apertar(letra);
				respondeu++;
			}
			testar(viu && letras && respondeu >= 5 && certas >= 3 && errou && passo && quadros > 10,
				$"SALA420.3 WASD e esquiva   [arte {viu}, letras {letras}, respostas {respondeu}, certas {certas}, erro {errou}, passo {passo}, fotos {quadros}]");
			testar(mundo.PosicaoLocal == inicioPos, "SALA420.4 QTE nao desloca o corpo real");

			testar(cena.VerificaSobreposicao420(), "SALA420.9 protege o desenho se treinar na maquina");
			cli.SendActivity(Protocol.Activity.Meditando);
			cli.PedirFocado(true);
			await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
			testar(cli.Rodada420 == 0 && cli.FocoModo == Jandirus.Core.Stats.TreinoFocado.ModoMeditacao, "SALA420.7 a meditacao encerra a rodada anterior");
			cli.SoltarFocado();
			cli.SendActivity(Protocol.Activity.Parado);
			await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
			cli.SendVerbo("mundo412", "oficina");
			await ToSignal(GetTree().CreateTimer(.45), SceneTreeTimer.SignalName.Timeout);
			q = cli.Ofertas412!;
			indice = q.Linhas.FindIndex(l => l.Botao && l.Rotulo == treinar);
			if (indice >= 0) cli.SendVerbo("mundo412", $"{q.Nonce}|{indice}|");
			await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
			testar(cli.NosRobos420, "SALA420.8 volta a treinar depois de meditar");
		}
		finally { cli.SoltarFocado(); cli.SendActivity(Protocol.Activity.Parado); }
		await ToSignal(GetTree().CreateTimer(.45), SceneTreeTimer.SignalName.Timeout);
		testar(!cli.NosRobos420 && cli.Rodada420 == 0 && cena.Desvio420 == Vector2.Zero, "SALA420.5 fim restaura o desenho");
	}
}
#endif
