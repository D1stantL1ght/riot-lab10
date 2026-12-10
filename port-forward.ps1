while ($true) {
    kubectl port-forward service/riot-server 8890:8888
    Start-Sleep -Seconds 2
}