pipeline {
    agent any

    environment {
        IMAGE_NAME = 'tuteclass-backend:develop'
        TEST_IMAGE = 'tuteclass-backend-test:latest'
    }

    stages {

        stage('Checkout') {
            steps {
                checkout scm
            }
        }

        stage('Test') {
            steps {
                sh '''
                    docker build \
                        --target test \
                        -t ${TEST_IMAGE} \
                        .
                '''
            }
        }

        stage('Docker Build') {
            steps {
                sh '''
                    docker build \
                        -t ${IMAGE_NAME} \
                        .
                '''
            }
        }

        stage('Deploy') {
            steps {
                sh 'docker compose up -d --no-build'
            }
        }

        stage('Health Check') {
            steps {
                sh '''
                    for i in 1 2 3 4 5 6; do
                        if curl -f http://host.docker.internal:8080/api/health/ping; then
                            echo "API is healthy."
                            exit 0
                        fi

                        sleep 5
                    done

                    exit 1
                '''
            }
        }
    }

    post {
        success {
            echo 'CI/CD completed successfully.'
        }

        failure {
            echo 'CI/CD failed.'
            sh 'docker compose logs --tail=100 api || true'
        }

        always {
            sh '''
                docker image rm ${TEST_IMAGE} || true
                docker image prune -f || true
            '''
        }
    }
}