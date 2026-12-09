BPF_CC ?= clang
PREFIX ?= /usr/local
CFLAGS ?= -O2 -g -Wall -Wextra -Werror -mcpu=v1

.PHONY: all clean check install install-service
all: foxgate.bpf.o
foxgate.bpf.o: foxgate.bpf.c
	$(BPF_CC) -target bpf $(CFLAGS) -c $< -o $@
check: all
	bash -n foxgate
	readelf -S foxgate.bpf.o | grep -q 'cgroup_skb/egress'
	readelf -S foxgate.bpf.o | grep -q 'cgroup_skb/ingress'
install: all
	install -D -m 0755 foxgate $(DESTDIR)$(PREFIX)/sbin/foxgate
	install -D -m 0644 foxgate.bpf.o $(DESTDIR)$(PREFIX)/lib/foxgate/foxgate.bpf.o
install-service: install
	install -D -m 0644 foxgate.service $(DESTDIR)/etc/systemd/system/foxgate.service
	@echo 'Run systemctl daemon-reload, then explicitly enable foxgate.service after a console-access test.'
clean:
	rm -f foxgate.bpf.o
