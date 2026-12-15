using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// AS FAMILIAS 16 E 17 DA `--esferateste` (2026-12-06, o pedido 302) -- AS ESFERAS POR JOGADOR NO PORUNGA DE NAMEK. O dono: *"Tem esse bug
/// esquisito das esferas quando coloca pra elas serem locias, q tem mais de 7 esferas no mapa, o jogsdor pega 7 mas o jogo diz q ele so
/// pegou 3 e n consegue invocar o dragao, parece q ta bem bugado esferas no modo client side, investigue e resolva"*.
///
/// A familia 15 (o pedido 195) mede o modo com um set de JOGADOR na Terra, e la ele sempre funcionou. O defeito do print morava no set
/// ETERNO: o Porunga tem o id 0 (`Esferas.IdDoSetEterno`), e a copia dele nasce apontando pro set 0. Aqui, pela chave do admin, pelo
/// tique, pelo pegar, pelo invocar e pelo disco de producao, com o host e mais dois cacadores em Namek (a familia 16):
///   Q1.  ligado o modo, a tela do host recebe NA HORA as sete do Porunga dele;
///   Q2.  tres tiques depois ele tem UMA copia, e nao duas;
///   Q3.  com tres cacadores no planeta a tela de cada um continua com sete, uma de cada estrela, de um set so -- e uma estatua so;
///   Q4.  em Namek ha o set do servidor e uma copia por cacador -- nenhuma copia de copia --, e o radar acha sete sinais;
///   Q11. o `db_ver` de Namek diz que as sete sao so dele;
///   Q5.  o gesto do print: pegar as sete da tela, uma de cada estrela, e invocar -- a mochila diz 7/7, nao sobra oitava esfera pra pegar,
///        e o Porunga sobe;
///   Q6.  desligado o modo nao sobra copia do Porunga: Namek volta a ter so o set do servidor (e a copia que sobrasse na memoria nao
///        apareceria na tela nem no radar, nem voltaria do disco);
///   Q7.  o disco guarda uma copia por cacador;
///   Q8.  o `esferas.json` gravado ANTES do conserto (as copias do Porunga com cara de set do servidor, e as copias delas) e curado na
///        carga, e a espera gasta nao se perde;
///   Q10. a copia do Porunga que ficar sem o Porunga some, e some da tela;
///   Q9.  o soldado de saga nao vai atras de esfera que ninguem ve (o set do servidor que dorme por baixo, a copia de um jogador).
/// E na Terra, com a estatua de um jogador (a familia 17):
///   R1. a janela do dragao continua oferecendo "Derrubar a estatua" a quem esta ao lado dela;
///   R4. a previa da limpeza total conta a estatua, e nao as copias dela;
///   R2. a copia acompanha o criador da estatua (o Cla do Dragao que a desperta e vira o criador);
///   R3. derrubada a estatua, as copias caem junto na hora e as sete somem da tela de quem as via.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>O ultimo `S2C.Esferas` que chegou a este jogador, lido do fio (vazio = nenhum chegou).</summary>
	private static List<CoisaNoFio> UltimoPacoteDasEsferas(List<(int Para, byte[] Fio)> fio, int jogador)
	{
		int ultimo = fio.FindLastIndex(p => p.Para == jogador);
		return ultimo < 0 ? [] : LerOFioDasEsferas(fio[ultimo].Fio);
	}

	/// <summary>As ESFERAS de um pacote (sem as Black Star, que sao do servidor pra todos): o que a tela desenha no chao.</summary>
	private static List<CoisaNoFio> EsferasDoPacote(List<CoisaNoFio> pacote) =>
		[.. pacote.Where(c => c.Tipo == Protocol.CoisaDeEsfera.Esfera && c.Id / 10 != EsferasNegras.IdDoSet)];

	/// <summary>Sete esferas, uma de cada estrela, todas do mesmo set: o que a tela de um cacador tem de mostrar.</summary>
	private static bool SeteDeUmSet(List<CoisaNoFio> tela) =>
		tela.Count == Esferas.Total && tela.Select(c => c.Id / 10).Distinct().Count() == 1
		&& tela.Select(c => c.Numero).Distinct().Count() == Esferas.Total;

	private static string ResumoDaTela(List<CoisaNoFio> tela) =>
		$"{tela.Count} esfera(s) de {tela.Select(c => c.Id / 10).Distinct().Count()} set(s), "
		+ $"{tela.GroupBy(c => c.Numero).Count(g => g.Count() > 1)} estrela(s) repetida(s)";

	/// <summary>A familia 16: o Porunga por jogador, em Namek. Ver o cabecalho.</summary>
	private void SecaoDoPorungaPorJogador(ChecagemDeEsfera Checa, ServerPlayer pl)
	{
		GD.Print("  -- 16. (o pedido 302) o PORUNGA por jogador: Namek, com tres cacadores --");
		const int T = ZoneCollision.TileSize;
		ZoneKey namek = ZoneKey.Premade(Esferas.PlanetaEterno);
		SetDeEsferas? Porunga() => _sets.Find(s => s.Eterno && s.SoDe.Length == 0);
		int CopiasEmNamekDe(ServerPlayer quem) => _sets.Count(s => s.SoDe.Length > 0 && s.SoDe == quem.Assinatura && s.Zona.Hash == namek.Hash);
		void TirarAsCopias()
		{
			foreach (SetDeEsferas c in _sets.Where(s => s.SoDe.Length > 0).ToList())
			{
				_esferas.RemoveAll(e => e.Set == c.Id);
				_sets.Remove(c);
			}
		}

		Checa("(montagem) o Porunga do servidor esta de pe em Namek", Porunga() is { } montado && montado.Zona.Hash == namek.Hash);
		if (Porunga() is not { } porunga) return;

		ZoneKey zonaDeAntes = pl.Zone;
		Vec2 posDeAntes = pl.Pos;
		foreach (Esfera e in _esferas.Where(x => x.Portador == pl.Id)) e.Portador = 0;
		MoveToZone(pl.Id, namek, PontoDeNascimento(namek));
		Vec2 casa = pl.Pos;
		foreach (int aberta in _invocacoes.Keys.ToList()) FecharAInvocacao(aberta, "");
		TirarAsCopias();
		// as sete do servidor no chao de Namek, e o set acordado e sem pedido gasto (as familias de antes mexem nele)
		foreach (Esfera e in _esferas.Where(x => x.Set == porunga.Id && (x.Portador != 0 || x.Zona.Hash != namek.Hash))) PorNoChao(e, casa, namek);
		porunga.AtivoEm = TempoDoMundo - 1;
		porunga.Pedidos = 0;

		// UMA COPIA COMO O CODIGO DE ANTES A GRAVAVA (e como o conserto a deixa, quando e a do proprio Porunga): feita a mao, sem sorteio
		SetDeEsferas Torta(int id, int baseDela, ServerPlayer dono)
		{
			var t = new SetDeEsferas
			{
				Id = id, Base = baseDela, SoDe = dono.Assinatura, Eterno = true, Ex = porunga.Ex, Ey = porunga.Ey, Poder = porunga.Poder,
				Desejos = porunga.Desejos, OffTime = porunga.OffTime, AtivoEm = porunga.AtivoEm, NomeDoDragao = porunga.NomeDoDragao,
				TituloDoDragao = porunga.TituloDoDragao, Dragao = porunga.Dragao, Folha = porunga.Folha,
			};
			t.PorZona(namek);
			_sets.Add(t);
			for (int n = 1; n <= Esferas.Total; n++)
			{
				var e = new Esfera { Set = id, Numero = n };
				PorNoChao(e, casa + new Vec2(n * T, 0), namek);
				_esferas.Add(e);
			}
			return t;
		}

		var corposDaBancada = new List<ServerPlayer>();
		List<(int Para, byte[] Fio)> fio = [];
		List<string> falas = [];
		CopiaAteDeCorpoSemTelaDeTeste = true;
		EscutaDoFioDasEsferas = fio;
		EscutaDeAvisos = falas;
		try
		{
			// ---- Q1. ligado pela chave do admin: a copia do host nasce ali mesmo, e chega a tela dele
			Verbo(pl, VerboDasEsferasPorJogador, "ligar");
			List<CoisaNoFio> naHora = EsferasDoPacote(UltimoPacoteDasEsferas(fio, pl.Id));
			Checa("(o pedido 302) Q1. **LIGADO O MODO, A TELA DO HOST RECEBE NA HORA AS SETE DO PORUNGA DELE**: o ultimo pacote traz sete esferas de "
				  + "Namek, uma de cada estrela, de um set so", SeteDeUmSet(naHora), ResumoDaTela(naHora));

			// ---- Q2. uma copia, e nao duas
			for (int i = 0; i < 3; i++) TickDasEsferas();
			Checa("(o pedido 302) Q2. ...e tres tiques depois ele tem UMA copia do Porunga, e nao duas", CopiasEmNamekDe(pl) == 1,
				  $"{CopiasEmNamekDe(pl)} copia(s) do host");

			// ---- Q3 e Q4. mais dois cacadores chegam a Namek, cada um com a propria identidade
			ServerPlayer Cacador(string nome, string conta, int aoLado)
			{
				var c = new ServerPlayer
				{
					Id = _nextId++, Peer = null, Name = nome, Race = "Human", Genero = "Male", Idade = 25,
					Zone = namek, Pos = casa + new Vec2(aoLado * T, 0), Conta = conta, Slot = 0,
					Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 100_000 },
					Livro = new Jandirus.Core.Skills.SkillBook(),
				};
				c.Ficha.Class = "Normal";
				PorNoMundo(c);
				corposDaBancada.Add(c);
				return c;
			}
			ServerPlayer cacadorB = Cacador("bancada: o cacador B", "bancada_porunga_b", 3);
			ServerPlayer cacadorC = Cacador("bancada: o cacador C", "bancada_porunga_c", 6);
			for (int i = 0; i < 3; i++) TickDasEsferas();
			MandarEsferas(namek);
			List<CoisaNoFio> pacoteComTres = UltimoPacoteDasEsferas(fio, pl.Id);
			List<CoisaNoFio> comTres = EsferasDoPacote(pacoteComTres);
			int estatuasNaTela = pacoteComTres.Count(c => c.Tipo == Protocol.CoisaDeEsfera.Estatua);
			Checa("(o pedido 302) Q3. **COM TRES CACADORES EM NAMEK A TELA DE CADA UM CONTINUA COM SETE** (o print do dono: mais de sete esferas no "
				  + "mapa, e uma segunda de sete estrelas): a do host recebe sete, uma de cada estrela, de um set so -- e uma estatua so",
				  SeteDeUmSet(comTres) && estatuasNaTela == 1, $"{ResumoDaTela(comTres)}; {estatuasNaTela} estatua(s)");
			int doB = OQueAZonaMostra(namek, cacadorB).NoChao.Count, doC = OQueAZonaMostra(namek, cacadorC).NoChao.Count;
			Checa("(o pedido 302) Q3b. ...e o pacote de cada um dos outros dois leva as sete dele", doB == Esferas.Total && doC == Esferas.Total,
				  $"B {doB}, C {doC}");
			int emNamek = _sets.Count(s => s.Zona.Hash == namek.Hash);
			int copiasDeCopia = _sets.Count(s => s.SoDe.Length > 0 && _sets.Exists(x => x.Id == s.Base && x.SoDe.Length > 0));
			Checa("(o pedido 302) Q4. **UMA COPIA POR CACADOR, E NENHUMA COPIA DE COPIA**: em Namek, o set do servidor e tres copias -- e o robo "
				  + "do cartao conta as tres",
				  emNamek == 4 && copiasDeCopia == 0 && CopiasEmNamekDe(pl) == 1 && CopiasEmNamekDe(cacadorB) == 1 && CopiasEmNamekDe(cacadorC) == 1
				  && EsferasPorJogadorDeTeste.Copias == 3,
				  $"{emNamek} set(s) em Namek; {copiasDeCopia} copia(s) de copia; host {CopiasEmNamekDe(pl)}, B {CopiasEmNamekDe(cacadorB)}, "
				  + $"C {CopiasEmNamekDe(cacadorC)}; o robo conta {EsferasPorJogadorDeTeste.Copias}");
			int sinais = SinaisDoRadar(pl).Count;
			Checa("(o pedido 302) Q4b. ...e o radar do host acha sete sinais", sinais == Esferas.Total, $"{sinais} sinal(is)");

			// ---- Q11. o `db_ver` diz que as sete sao so dele
			falas.Clear();
			VerAsEsferas(pl);
			Checa("(o pedido 302) Q11. **O `db_ver` DE NAMEK DIZ QUE AS SETE SAO SO DELE**: a copia do Porunga se apresenta como copia",
				  falas.Exists(f => f.Contains("ESFERAS POR JOGADOR: estas sete são só suas", StringComparison.Ordinal)), string.Join(" | ", falas));

			// ---- Q5. o gesto do print: as sete da tela, uma de cada estrela, alternando entre os sets que a tela mostra, e o invocar
			List<SetDeEsferas> setsDaTela = [.. _sets.Where(s => s.Zona.Hash == namek.Hash && VeOSet(pl, s)).OrderBy(s => s.Id)];
			falas.Clear();
			for (int n = 1; n <= Esferas.Total && setsDaTela.Count > 0; n++)
			{
				SetDeEsferas de = setsDaTela[n % setsDaTela.Count];
				if (_esferas.Find(e => e.Set == de.Id && e.Numero == n && e.Portador == 0) is not { } alvo) continue;
				pl.Pos = new Vec2(alvo.X, alvo.Y);
				PegarEsfera(pl);
			}
			int naMao = QuantasCarrega(pl.Id);
			bool disseSete = falas.Exists(f => f.Contains($"({Esferas.Total}/{Esferas.Total} com você)", StringComparison.Ordinal));
			int aindaNaTela = _esferas.Count(e => e.Portador == 0 && e.Zona.Hash == namek.Hash && VeAEsfera(pl, e));
			pl.Pos = casa;
			InvocarODragao(pl);
			bool subiu = _invocacoes.Values.Any(i => i.Invocador == pl.Id);
			string recusa = falas.LastOrDefault(f => f.Contains("esferas estão reunidas", StringComparison.Ordinal)) ?? "";
			Checa("(o pedido 302) Q5. **O GESTO DO PRINT: PEGA AS SETE DA TELA, UMA DE CADA ESTRELA, E INVOCA** -- pelo pegar e pelo invocar de "
				  + "producao, alternando entre os sets que a tela dele mostra: a mochila diz 7/7 e o Porunga sobe",
				  naMao == Esferas.Total && disseSete && subiu && recusa.Length == 0,
				  $"{setsDaTela.Count} set(s) na tela; {naMao} na mao (o 7/7 foi dito: {disseSete}); dragao de pe: {subiu}; o jogo disse: "
				  + (recusa.Length > 0 ? recusa : falas.LastOrDefault() ?? "nada"));
			Checa("(o pedido 302) Q5b. ...e com as sete na mochila nao sobra esfera na tela dele pra pegar (a oitava do print, o \"8/7\")",
				  aindaNaTela == 0, $"{aindaNaTela} esfera(s) ainda no chao da tela dele");

			// ---- Q12. (2026-12-09, o pedido 350) o host GASTA os pedidos da copia DELE: as copias do B e do C e o Porunga do servidor seguem
			// acesos. O dono: *"parece q quando um jogador usa as esferas no modo local, todas de todos os jogadores viram pedra"*. A leitura do
			// codigo nao achou caminho do desejo de um pras copias dos outros (o desejo escreve so o set da invocacao dele); esta e a MEDIDA:
			// os pedidos pelo funil de producao (`PedirDesejo`, o do `db_desejar`), e a tela do B e a do C montadas pelo pacote de producao
			// (`PacoteDasEsferas`), como o `MandarEsferas` as mandaria -- os cacadores nao tem `Peer`, entao o pacote deles e montado aqui.
			SetDeEsferas? minha = CopiaDe(pl, porunga), deB = CopiaDe(cacadorB, porunga), deC = CopiaDe(cacadorC, porunga);
			bool montou = minha != null && deB != null && deC != null && _invocacoes.ContainsKey(minha.Id) && SetAtivo(deB) && SetAtivo(deC);
			Checa("(montagem) Q12: as tres copias acesas e o Porunga da copia do host de pe", montou,
				  $"host {minha?.Id}, B {deB?.Id}, C {deC?.Id}; o dragao do host de pe: {minha != null && _invocacoes.ContainsKey(minha.Id)}");
			if (montou)
			{
				static (double, int, bool, int) Foto(SetDeEsferas s) => (s.AtivoEm, s.Pedidos, s.Inerte, s.Ciclo);
				var (fotoB, fotoC, fotoP) = (Foto(deB!), Foto(deC!), Foto(porunga));
				int radarB = SinaisDoRadar(cacadorB).Count, radarC = SinaisDoRadar(cacadorC).Count;
				for (int k = 0; k < minha!.Desejos && _invocacoes.ContainsKey(minha.Id); k++) PedirDesejo(pl, "nada");
				for (int i = 0; i < 3; i++) TickDasEsferas();
				MandarEsferas(namek);
				Checa("(montagem) Q12: os pedidos do host foram gastos, o dragao dele sumiu e a copia dele virou pedra",
					  !SetAtivo(minha) && minha.Pedidos == minha.Desejos && !_invocacoes.ContainsKey(minha.Id), $"pedidos {minha.Pedidos}/{minha.Desejos}");
				string Tela(ServerPlayer quem, SetDeEsferas dele, int radarAntes, out bool acesa)
				{
					List<CoisaNoFio> pacote = LerOFioDasEsferas(PacoteDasEsferas(namek, quem).CopyData());
					List<CoisaNoFio> esferas = EsferasDoPacote(pacote);
					int radar = SinaisDoRadar(quem).Count;
					acesa = SetAtivo(dele) && SeteDeUmSet(esferas) && esferas.TrueForAll(c => c.Id / 10 == dele.Id && !c.Apagada)
							&& pacote.Where(c => c.Tipo == Protocol.CoisaDeEsfera.Estatua).All(c => !c.Apagada) && radar == radarAntes;
					return $"{ResumoDaTela(esferas)}, {esferas.Count(c => c.Apagada)} apagada(s); radar {radarAntes} -> {radar}";
				}
				string telaB = Tela(cacadorB, deB!, radarB, out bool acesaB), telaC = Tela(cacadorC, deC!, radarC, out bool acesaC);
				Checa("(o pedido 350) Q12. **O DESEJO DO HOST NAO VIRA PEDRA AS ESFERAS DOS OUTROS**: o set do B e o do C intocados, as sete "
					  + "acesas na tela de cada um, a estatua acesa e o radar com os mesmos sinais",
					  acesaB && acesaC && Foto(deB!) == fotoB && Foto(deC!) == fotoC, $"B: {telaB}; C: {telaC}");
				Checa("(o pedido 350) Q12b. ...nem o Porunga do servidor: o set de onde as copias nascem segue aceso e intocado",
					  SetAtivo(porunga) && Foto(porunga) == fotoP, $"acorda em {porunga.AtivoEm - TempoDoMundo:0} s; pedidos {porunga.Pedidos}");
			}
			foreach (int aberta in _invocacoes.Keys.ToList()) FecharAInvocacao(aberta, "");
			foreach (Esfera e in _esferas.Where(x => x.Portador == pl.Id)) PorNoChao(e, casa, namek);

			// ---- Q6. desligado
			Verbo(pl, VerboDasEsferasPorJogador, "desligar");
			TickDasEsferas();
			MandarEsferas(namek);
			List<CoisaNoFio> desligada = EsferasDoPacote(UltimoPacoteDasEsferas(fio, pl.Id));
			int setsDesligado = _sets.Count(s => s.Zona.Hash == namek.Hash);
			Checa("(o pedido 302) Q6. **DESLIGADO, NAO SOBRA COPIA DO PORUNGA**: em Namek fica so o set do servidor, e a tela do host recebe as sete "
				  + "dele", setsDesligado == 1 && SeteDeUmSet(desligada) && desligada.TrueForAll(c => c.Id / 10 == porunga.Id),
				  $"{setsDesligado} set(s) em Namek; tela: {ResumoDaTela(desligada)}");

			// ---- Q6b e Q8c. a copia do Porunga que o desligar de antes deixava pra tras (`Base == 0`: ele nao a apagava), na memoria e no disco
			TirarAsCopias();
			Torta(PrimeiroIdDeCopia, porunga.Id, pl);
			MandarEsferas(namek);
			List<CoisaNoFio> pacoteComASobra = UltimoPacoteDasEsferas(fio, pl.Id);
			List<CoisaNoFio> comASobra = EsferasDoPacote(pacoteComASobra);
			int estatuasComASobra = pacoteComASobra.Count(c => c.Tipo == Protocol.CoisaDeEsfera.Estatua);
			Checa("(o pedido 302) Q6b. ...a copia do Porunga que sobrasse na memoria com o modo DESLIGADO nao aparece na tela de ninguem: o host "
				  + "recebe as sete do servidor, e uma estatua so", SeteDeUmSet(comASobra) && comASobra.TrueForAll(c => c.Id / 10 == porunga.Id)
				  && estatuasComASobra == 1, $"{ResumoDaTela(comASobra)}; {estatuasComASobra} estatua(s)");
			int sinaisComASobra = SinaisDoRadar(pl).Count;
			Checa("(o pedido 302) Q6c. ...nem no radar dele", sinaisComASobra == Esferas.Total, $"{sinaisComASobra} sinal(is)");
			SalvarEsferas();
			CarregarEsferas();
			if (Porunga() is not { } semCopia) { Checa("(montagem) o Porunga do servidor voltou do arquivo de antes, modo desligado", false); return; }
			porunga = semCopia;
			int semOModo = _sets.Count(s => s.Zona.Hash == namek.Hash);
			Checa("(o pedido 302) Q8c. ...e o `esferas.json` de antes com o modo DESLIGADO volta do disco sem copia nenhuma: Namek so com o set do "
				  + "servidor", !_esferasPorJogador && semOModo == 1 && !_sets.Exists(s => s.SoDe.Length > 0),
				  $"modo {_esferasPorJogador}; {semOModo} set(s) em Namek; {_sets.Count(s => s.SoDe.Length > 0)} copia(s)");
			TirarAsCopias();

			// ---- Q7. o disco, com o modo ligado
			Verbo(pl, VerboDasEsferasPorJogador, "ligar");
			for (int i = 0; i < 3; i++) TickDasEsferas();
			SalvarEsferas();
			_esferasPorJogador = false;
			CarregarEsferas();
			int comUma = new[] { pl, cacadorB, cacadorC }.Count(q => CopiasEmNamekDe(q) == 1);
			int noDisco = _sets.Count(s => s.Zona.Hash == namek.Hash);
			Checa("(o pedido 302) Q7. **O DISCO GUARDA UMA COPIA DO PORUNGA POR CACADOR**: relido o `esferas.json`, o modo volta ligado, cada um dos "
				  + "tres tem a sua copia, e Namek tem quatro sets", _esferasPorJogador && comUma == 3 && noDisco == 4,
				  $"modo {_esferasPorJogador}; {comUma} de 3 cacadores com uma copia; {noDisco} set(s) em Namek");
			if (Porunga() is not { } relido) { Checa("(montagem) o Porunga do servidor voltou do disco", false); return; }
			porunga = relido;

			// ---- Q8. O ARQUIVO GRAVADO ANTES DO CONSERTO, montado a mao como o codigo de antes o deixava: a copia do Porunga de cada jogador
			// com `Base == 0` (lida como set do servidor: ninguem a via), e uma copia de CADA uma delas pra cada jogador (as que eles viam).
			TirarAsCopias();
			Torta(PrimeiroIdDeCopia, porunga.Id, pl);
			Torta(PrimeiroIdDeCopia + 1, PrimeiroIdDeCopia, pl);
			Torta(PrimeiroIdDeCopia + 2, porunga.Id, cacadorB);
			Torta(PrimeiroIdDeCopia + 3, PrimeiroIdDeCopia, cacadorB);
			SetDeEsferas gasta = Torta(PrimeiroIdDeCopia + 4, PrimeiroIdDeCopia + 2, pl);
			Torta(PrimeiroIdDeCopia + 5, PrimeiroIdDeCopia + 2, cacadorB);
			double esperaGasta = Math.Floor(TempoDoMundo) + 3000;   // o host ja pediu os tres nessa copia: ela dorme, com a conta cheia
			gasta.AtivoEm = esperaGasta;
			gasta.Pedidos = porunga.Desejos;
			_esferasPorJogador = true;
			SalvarEsferas();
			_esferasPorJogador = false;
			CarregarEsferas();
			if (Porunga() is not { } curado) { Checa("(montagem) o Porunga do servidor voltou do arquivo de antes", false); return; }
			porunga = curado;
			int curadas = _sets.Count(s => s.Zona.Hash == namek.Hash);
			int esferasEmNamek = _esferas.Count(e => SetPorId(e.Set) is { } s && s.Zona.Hash == namek.Hash);
			SetDeEsferas? ficou = _sets.Find(s => s.SoDe == pl.Assinatura && s.Zona.Hash == namek.Hash);
			Checa("(o pedido 302) Q8. **O ARQUIVO GRAVADO ANTES DO CONSERTO E CURADO NA CARGA**: as copias de copia somem, e fica UMA copia do "
				  + "Porunga por jogador, a que ele ve -- em Namek o set do servidor e duas copias, com as sete de cada",
				  _esferasPorJogador && curadas == 3 && CopiasEmNamekDe(pl) == 1 && CopiasEmNamekDe(cacadorB) == 1
				  && esferasEmNamek == 3 * Esferas.Total && ficou != null && VeOSet(pl, ficou),
				  $"modo {_esferasPorJogador}; {curadas} set(s) e {esferasEmNamek} esfera(s) em Namek; host {CopiasEmNamekDe(pl)}, "
				  + $"B {CopiasEmNamekDe(cacadorB)}; o host ve a dele: {ficou != null && VeOSet(pl, ficou)}");
			Checa("(o pedido 302) Q8b. ...e a espera e os pedidos gastos da copia que some passam pra que fica: quem ja pediu nao ganha os "
				  + "pedidos de volta", ficou != null && ficou.AtivoEm == esperaGasta && ficou.Pedidos == porunga.Desejos,
				  $"acorda em {(ficou?.AtivoEm ?? 0) - TempoDoMundo:0} s (era em {esperaGasta - TempoDoMundo:0} s); pedidos {ficou?.Pedidos}");

			// ---- Q10. a rede: a copia do Porunga que ficar sem o Porunga (uma porta que nao passe pelo enterro do planeta) some, e some da tela
			TirarAsCopias();
			TickDasEsferas();
			List<Esfera> asDoServidor = [.. _esferas.Where(e => e.Set == porunga.Id)];
			_esferas.RemoveAll(e => e.Set == porunga.Id);
			_sets.Remove(porunga);
			fio.Clear();
			ManterAsCopiasDasEsferas();
			bool chegouAoHost = fio.Exists(p => p.Para == pl.Id);
			List<CoisaNoFio> semOPorunga = EsferasDoPacote(UltimoPacoteDasEsferas(fio, pl.Id));
			int copiasSemBase = _sets.Count(s => s.SoDe.Length > 0);
			_sets.Insert(0, porunga);
			_esferas.AddRange(asDoServidor);
			Checa("(o pedido 302) Q10. **A COPIA DO PORUNGA SEM O PORUNGA SOME, E SOME DA TELA**: tirado o set do servidor, a manutencao das copias "
				  + "apaga as tres e manda o pacote -- a tela do host fica sem esfera", copiasSemBase == 0 && chegouAoHost && semOPorunga.Count == 0,
				  $"{copiasSemBase} copia(s) sem set; pacote ao host: {chegouAoHost}; tela: {ResumoDaTela(semOPorunga)}");

			// ---- Q9. o soldado de saga, num canto de Namek sem ninguem a trinta tiles, com uma esfera a um tile dele
			Verbo(pl, VerboDasEsferasPorJogador, "desligar");
			TirarAsCopias();
			EloDaSaga? elo = Array.Find(_cadeia, e => e.Tropa != null && e.Chefes.Any(ch => ch.Molde == "freeza_namek"));
			ZoneCollision? mapa = MapaDaZonaOuCatalogo(namek);
			if (elo?.Tropa is not { } tropa || mapa == null || CantoVazioDeNamek(mapa, namek, 10) is not { } canto
				|| SoldadoNoPonto(elo, tropa, namek, canto) is not { } soldado)
			{
				Checa("(montagem) um soldado da tropa do Freeza num canto vazio de Namek", false);
				return;
			}
			corposDaBancada.Add(soldado);
			SoldadoDaTropa reg = _tropa[soldado.Id];
			Esfera doServidor = _esferas.First(e => e.Set == porunga.Id && e.Numero == 1);
			PorNoChao(doServidor, canto + new Vec2(T, 0), namek);
			EscolherOAlvoDoSoldado(soldado, reg);
			Checa("(o pedido 302) Q9a. (o controle) SEM o modo, o soldado de saga vai na esfera do chao ao lado dele -- a do set do servidor, "
				  + "que todos veem", ReferenceEquals(reg.Esfera, doServidor) && AlvoDoSoldadoValido(soldado, reg),
				  reg.Esfera is { } foi ? $"foi na do set #{foi.Set}" : "nao foi em nenhuma");

			Verbo(pl, VerboDasEsferasPorJogador, "ligar");
			TickDasEsferas();
			reg.Presa = 0;
			reg.Esfera = doServidor;
			Checa("(o pedido 302) Q9b. **LIGADO O MODO, A ESFERA DO SERVIDOR DEIXA DE SER ALVO**: o soldado que ia nela desiste na conferencia "
				  + "seguinte", !AlvoDoSoldadoValido(soldado, reg));
			foreach (Esfera daCopia in _esferas.Where(e => e.Numero == 2 && SetPorId(e.Set) is { } s && s.SoDe == pl.Assinatura).ToList())
				PorNoChao(daCopia, canto + new Vec2(2 * T, 0), namek);
			EscolherOAlvoDoSoldado(soldado, reg);
			Checa("(o pedido 302) Q9. **COM AS ESFERAS POR JOGADOR O SOLDADO DE SAGA NAO VAI ATRAS DE ESFERA QUE NINGUEM VE**: a um tile dele a do set "
				  + "do servidor (que dorme por baixo), a dois a da copia do host -- e ele nao escolhe nenhuma", reg.Esfera == null,
				  reg.Esfera is { } pegaria ? $"foi na {Esferas.NomeDaEsfera(pegaria.Numero)} do set #{pegaria.Set}" : "");
		}
		finally
		{
			_esferasPorJogador = false;
			CopiaAteDeCorpoSemTelaDeTeste = false;
			EscutaDoFioDasEsferas = null;
			EscutaDeAvisos = null;
			_invocacoes.Clear();
			TirarAsCopias();
			if (Porunga() == null) _sets.Insert(0, porunga);
			foreach (Esfera e in _esferas.Where(x => x.Portador == pl.Id)) e.Portador = 0;
			foreach (ServerPlayer c in corposDaBancada)
			{
				_tropa.Remove(c.Id);
				RemoverNpc(c);
			}
			MoveToZone(pl.Id, zonaDeAntes, posDeAntes);
		}
	}

	/// <summary>A familia 17: a estatua de um jogador, na Terra, com as copias. Ver o cabecalho.</summary>
	private void SecaoDaEstatuaComAsCopias(ChecagemDeEsfera Checa, ServerPlayer pl)
	{
		GD.Print("  -- 17. (o pedido 302) a estatua de jogador com as copias: derrubar, a previa da limpeza, o criador novo e a tela depois da queda --");
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade("Earth");
		if (pl.Zone.Hash != terra.Hash) MoveToZone(pl.Id, terra, PontoDeNascimento(terra));
		_invocacoes.Clear();
		foreach (SetDeEsferas velho in _sets.Where(s => !s.Eterno && s.Zona.Hash == terra.Hash).ToList())
		{
			_esferas.RemoveAll(e => e.Set == velho.Id);
			_sets.Remove(velho);
		}

		// O SET DO SERVIDOR na Terra, acordado, com o host de criador e ao lado da estatua (o molde da familia 15)
		var b = new SetDeEsferas
		{
			Id = ProximoIdDeSet(), CriadorSig = pl.Assinatura, CriadorConta = pl.Conta, CriadorNome = pl.Name,
			Poder = 5_000_000, Desejos = 1, Ex = pl.Pos.X, Ey = pl.Pos.Y, NomeDoDragao = Esferas.NomeDoShenlong,
		};
		b.PorZona(terra);
		_sets.Add(b);
		RefazerAsEsferas(b);
		b.AtivoEm = TempoDoMundo - 1;

		// O NAMEKUSEIJIN DO CLA DO DRAGAO QUE DESPERTA A ESTATUA SEM CRIADOR, com a propria identidade
		var doCla = new ServerPlayer
		{
			Id = _nextId++, Peer = null, Name = "bancada: o Cla do Dragao", Race = "Namekian", Class = "Dragon clan", Genero = "Male", Idade = 25,
			Zone = terra, Pos = pl.Pos + new Vec2(3 * T, 0), Conta = "bancada_esferas_cla", Slot = 0,
			Ficha = new Jandirus.Core.Stats.Fighter { Race = "Namekian", BP = 100_000 },
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		doCla.Ficha.Class = "Dragon clan";
		PorNoMundo(doCla);
		SistemaDoMundo? daLimpeza = _sistemasDoMundo.Find(x => x.Arquivos.Contains("esferas.json"));
		int naPreviaSemOModo = daLimpeza?.Contar() ?? -1;
		List<(int Para, byte[] Fio)> fio = [];
		List<string> falas = [];
		CopiaAteDeCorpoSemTelaDeTeste = true;
		EscutaDoFioDasEsferas = fio;
		EscutaDeAvisos = falas;
		try
		{
			Verbo(pl, VerboDasEsferasPorJogador, "ligar");
			TickDasEsferas();
			SetDeEsferas? minha = _sets.Find(s => s.SoDe == pl.Assinatura && s.Base == b.Id);
			int copiasNaTerra = _sets.Count(s => s.SoDe.Length > 0 && s.Zona.Hash == terra.Hash);
			Checa("(montagem) com o modo ligado o host e o do Cla tem cada um a copia do set da Terra, e o host esta ao lado da estatua",
				  minha != null && copiasNaTerra == 2 && ReferenceEquals(EstatuaAoAlcance(pl), b) && daLimpeza != null, $"{copiasNaTerra} copia(s)");
			if (minha == null || daLimpeza == null) return;

			// ---- R1. a linha "Derrubar a estatua" da janela do dragao
			bool oferece = QueDragaoEsteJogadorVe(pl, QualDragao.Nenhum).Menu.Entradas.Exists(e => e.Id == AcoesDoDragao.Derrubar);
			Checa("(o pedido 302) R1. **A JANELA DO DRAGAO CONTINUA OFERECENDO \"Derrubar a estatua\" COM O MODO LIGADO**: a quem esta ao lado dela, "
				  + "como sem o modo -- a janela mostra o set da copia dele, e a estatua e a do servidor", oferece);

			// ---- R4. a previa da limpeza total
			int naPrevia = daLimpeza.Contar();
			Checa("(o pedido 302) R4. **A PREVIA DA LIMPEZA TOTAL CONTA A ESTATUA, E NAO AS COPIAS**: com duas copias de jogador de pe, ela diz o "
				  + "mesmo numero de sets de esferas de jogador que dizia sem o modo", naPrevia == naPreviaSemOModo,
				  $"{naPrevia} com as copias, {naPreviaSemOModo} sem o modo");

			// ---- R2. a copia acompanha o criador da estatua: a vaga de quem a ergueu e reciclada, e o Cla do Dragao a desperta
			AdormecerAEstatua(pl.Assinatura);
			ReviverOSet(doCla);
			TickDasEsferas();
			Checa("(o pedido 302) R2. **A COPIA ACOMPANHA O CRIADOR DA ESTATUA**: desperta por outro Namekuseijin do Cla do Dragao (que vira o "
				  + "criador dela), a copia de cada jogador passa a dizer o criador novo -- a assinatura, a conta e o nome",
				  b.CriadorSig == doCla.Assinatura && !b.Inerte && !minha.Inerte
				  && minha.CriadorSig == b.CriadorSig && minha.CriadorConta == b.CriadorConta && minha.CriadorNome == b.CriadorNome,
				  $"a estatua diz '{b.CriadorNome}' (inerte {b.Inerte}); a copia diz '{minha.CriadorNome}', assinatura '{minha.CriadorSig}'");
			// ...e o que isso muda: o criador novo morre, a estatua fica inerte -- e ela TEM criador, so ele a desperta
			b.Inerte = true;
			TickDasEsferas();
			falas.Clear();
			VerAsEsferas(pl);
			Checa("(o pedido 302) R2b. ...e com a estatua inerte pela morte do criador novo, o mundo nao diz que ela esta sem criador: o fato "
				  + "que acende \"Despertar as esferas\" pro Cla do Dragao fica apagado, e o `db_ver` diz que so quem as criou as desperta",
				  minha.Inerte && !EstatuaSemCriadorAqui(terra)
				  && falas.Exists(f => f.Contains("INERTES: só quem as criou pode despertá-las", StringComparison.Ordinal)),
				  $"copia inerte: {minha.Inerte}; sem criador aqui: {EstatuaSemCriadorAqui(terra)}; o db_ver: "
				  + (falas.Find(f => f.Contains("INERTES", StringComparison.Ordinal)) ?? "nao falou de inercia"));
			b.Inerte = false;
			TickDasEsferas();

			// ---- R3. derrubada a estatua, as copias caem junto e as sete somem da tela -- na hora, sem esperar o tique
			fio.Clear();
			DerrubarAEstatua(pl, "sim");
			bool chegou = fio.Exists(p => p.Para == pl.Id);
			List<CoisaNoFio> depois = EsferasDoPacote(UltimoPacoteDasEsferas(fio, pl.Id));
			copiasNaTerra = _sets.Count(s => s.SoDe.Length > 0 && s.Zona.Hash == terra.Hash);
			Checa("(o pedido 302) R3. **DERRUBADA A ESTATUA, AS COPIAS CAEM JUNTO E AS SETE SOMEM DA TELA**: na hora, sem esperar o tique -- o "
				  + "ultimo pacote que chega ao host nao traz mais esfera nenhuma", !_sets.Contains(b) && copiasNaTerra == 0 && chegou && depois.Count == 0,
				  $"estatua de pe: {_sets.Contains(b)}; {copiasNaTerra} copia(s) na Terra; pacote ao host: {chegou}; tela: {ResumoDaTela(depois)}");
		}
		finally
		{
			_esferasPorJogador = false;
			CopiaAteDeCorpoSemTelaDeTeste = false;
			EscutaDoFioDasEsferas = null;
			EscutaDeAvisos = null;
			_invocacoes.Clear();
			foreach (SetDeEsferas c in _sets.Where(s => s.SoDe.Length > 0 || ReferenceEquals(s, b)).ToList())
			{
				_esferas.RemoveAll(e => e.Set == c.Id);
				_sets.Remove(c);
			}
			RemoverNpc(doCla);
		}
	}

	// =====================================================================================================================
	// O PALCO DO ROBO `--diagesferaslocais` (as fotos do pedido 302): Namek com tres cacadores
	// =====================================================================================================================
	/// <summary>Os dois cacadores do palco de baixo: o `DesfazerOPalcoDoPorungaPorJogadorDeTeste` os tira do mundo.</summary>
	private readonly List<ServerPlayer> _cacadoresDoPalcoDoPorunga = [];

	/// <summary>
	/// O PALCO DO PORUNGA POR JOGADOR: o host vai pro ponto de nascimento de Namek, o Porunga acorda sem pedido gasto, e dois cacadores de
	/// identidade propria ficam ao lado dele -- corpos sem tela, que ganham copia como os da familia 16 (o defeito do print precisava de mais
	/// de uma assinatura no planeta). A chave de bancada vale pra todo corpo sem tela do planeta: as cinco pessoas do palco dos desejos, que
	/// o robo monta antes, ganham copia tambem. Falso = Namek esta sem o Porunga.
	/// </summary>
	internal bool PalcoDoPorungaPorJogadorDeTeste(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || _sets.Find(s => s.Eterno && s.SoDe.Length == 0) is not { } porunga) return false;
		const int T = ZoneCollision.TileSize;
		ZoneKey namek = ZoneKey.Premade(Esferas.PlanetaEterno);
		foreach (Esfera e in _esferas.Where(x => x.Portador == pl.Id)) e.Portador = 0;
		MoveToZone(pl.Id, namek, PontoDeNascimento(namek));
		porunga.AtivoEm = TempoDoMundo - 1;
		porunga.Pedidos = 0;
		CopiaAteDeCorpoSemTelaDeTeste = true;
		foreach ((string nome, string conta, int aoLado, int acima) in new[] { ("Caçador B", "bancada_porunga_b", -2, -1), ("Caçador C", "bancada_porunga_c", 2, 1) })
		{
			int idDele = _nextId++;
			var c = new ServerPlayer
			{
				Id = idDele, Peer = null, Name = nome, Race = "Human", Genero = "Male", Idade = 25,
				Zone = namek, Pos = PontoLivreDe(namek, pl.Pos + new Vec2(aoLado * T, acima * T)), Conta = conta, Slot = 0, LastInputMs = NowMs(),
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 100_000 },
				Livro = new Jandirus.Core.Skills.SkillBook(),
				// a aparencia (e a troca de aparencias de baixo) e o que poe o cacador na tela do host: na rodada bt5, sem elas, nenhum dos dois
				// saiu na foto
				Visual = AparenciaDeNpc(new MoldeDeNpc { Id = "bancada_porunga", Racas = ["Human"], Classe = "Normal" }, "Human", "Male", (ulong)idDele),
			};
			c.Ficha.Class = "Normal";
			PorNoMundo(c);
			TrocarAparencias(c);
			_cacadoresDoPalcoDoPorunga.Add(c);
		}
		return true;
	}

	/// <summary>
	/// AS ESFERAS DE TODOS OS SETS DO PLANETA DO HOST EM RODA AO REDOR DELE, ao alcance da mao: as sete do set do servidor e as sete da copia
	/// de cada um que caca no planeta. Com o defeito do print a tela dele mostrava as de varios sets; com o conserto, so as sete da copia
	/// dele. Devolve quantos sets e quantas esferas foram pra roda.
	/// </summary>
	internal (int Sets, int Esferas) EsferasDoPlanetaAoRedorDeTeste(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return (0, 0);
		List<SetDeEsferas> daqui = [.. _sets.Where(s => s.Zona.Hash == pl.Zone.Hash)];
		const float raio = Esferas.AlcanceDePegar * 0.85f;
		int postas = 0;
		for (int i = 0; i < daqui.Count; i++)
			foreach (Esfera e in _esferas.Where(x => x.Set == daqui[i].Id))
			{
				// a roda de cada set gira um pouco em relacao a do anterior: as de sets diferentes nao se tampam na foto
				double angulo = (e.Numero - 1) * Math.Tau / Esferas.Total + i * 0.22;
				PorNoChao(e, new Vec2(pl.Pos.X + raio * (float)Math.Cos(angulo), pl.Pos.Y + raio * (float)Math.Sin(angulo)), pl.Zone);
				postas++;
			}
		MandarEsferas(pl.Zone);
		return (daqui.Count, postas);
	}

	/// <summary>O dragao que este jogador invocou esta de pe?</summary>
	internal bool DragaoInvocadoPorDeTeste(int id) => _invocacoes.Values.Any(i => i.Invocador == id);

	/// <summary>Quantos sets de esferas ha no planeta deste jogador (o do servidor e as copias).</summary>
	internal int SetsNoPlanetaDeTeste(int id) => _players.TryGetValue(id, out ServerPlayer? pl) ? _sets.Count(s => s.Zona.Hash == pl.Zone.Hash) : -1;

	/// <summary>Desfaz o palco: os dois cacadores saem do mundo e a chave de bancada desliga.</summary>
	internal void DesfazerOPalcoDoPorungaPorJogadorDeTeste()
	{
		foreach (ServerPlayer c in _cacadoresDoPalcoDoPorunga) RemoverNpc(c);
		_cacadoresDoPalcoDoPorunga.Clear();
		CopiaAteDeCorpoSemTelaDeTeste = false;
	}
}
